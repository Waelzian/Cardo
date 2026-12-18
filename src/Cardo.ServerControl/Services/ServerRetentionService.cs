using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Health;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 台账保留清理：过期入网 token、命令、传输、终端会话与软删服务器的库存快照。
/// 默认 DryRun 只记录数量，验收后再切换为真正删除。
/// </summary>
public sealed class ServerRetentionService(
    IServiceScopeFactory scopeFactory,
    TerminalRecordingService recordings,
    IOptions<ServerRetentionOptions> options,
    BackgroundServiceHealthRegistry backgroundHealth,
    IClock clock,
    ILogger<ServerRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(options.Value.IntervalMinutes, 5, 1440));
        var validity = interval + TimeSpan.FromMinutes(5);
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                await CleanupAsync(stoppingToken);
                backgroundHealth.Report("server-retention", true, null, validity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("server-retention", false, ex.Message, validity);
                logger.LogError(ex, "保留清理任务执行失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CleanupAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var now = clock.UtcNow;
        var dryRun = options.Value.DryRun;

        var commandCutoff = now.AddDays(-Math.Max(1, options.Value.CommandDays));
        var transferCutoff = now.AddDays(-Math.Max(1, options.Value.TransferDays));
        var terminalCutoff = now.AddDays(-Math.Max(1, options.Value.TerminalDays));
        var rawCutoff = now.UtcDateTime.AddDays(-Math.Max(1, options.Value.RawSampleDays));
        var rollupCutoff = now.UtcDateTime.AddDays(-Math.Max(1, options.Value.RollupDays));
        var deletedCutoff = now.AddDays(-7);

        var tokens = await db.ServerEnrollmentTokens
            .CountAsync(x => x.ExpiresAt < now || x.UsedAt != null, cancellationToken);

        var commands = await db.ServerCommands
            .CountAsync(x => x.RequestedAt < commandCutoff && x.TaskId == null, cancellationToken);

        var tasks = await db.ServerTasks
            .CountAsync(x => x.CreatedAt < commandCutoff, cancellationToken);

        var transfers = await db.ServerFileTransfers
            .CountAsync(x => x.StartedAt < transferCutoff, cancellationToken);

        var terminals = await db.ServerTerminalSessions
            .Where(x => x.Status == ServerTerminalStatuses.Closed
                        && (x.EndedAt ?? x.OpenedAt) < terminalCutoff)
            .Select(x => new { x.ServerId, x.Id })
            .ToListAsync(cancellationToken);

        var alertCutoff = now.AddDays(-Math.Max(1, options.Value.AlertEventDays));
        var updateCutoff = now.AddDays(-Math.Max(1, options.Value.AgentUpdateJobDays));

        var alerts = await db.AlertEvents
            .CountAsync(x => x.ResolvedAt != null && x.ResolvedAt < alertCutoff, cancellationToken);

        var updateJobs = await db.AgentUpdateJobs
            .CountAsync(x => x.Status != AgentUpdateJobStatuses.Running && x.CreatedAt < updateCutoff, cancellationToken);

        logger.LogInformation(
            "保留清理（{Mode}）：token {Tokens}、命令 {Commands}、批量任务 {Tasks}、传输 {Transfers}、终端 {Terminals}、告警事件 {Alerts}、更新任务 {UpdateJobs}。",
            dryRun ? "DryRun" : "执行",
            tokens,
            commands,
            tasks,
            transfers,
            terminals.Count,
            alerts,
            updateJobs);

        if (dryRun)
        {
            return;
        }

        await db.ServerEnrollmentTokens
            .Where(x => x.ExpiresAt < now || x.UsedAt != null)
            .ExecuteDeleteAsync(cancellationToken);

        // 先删过期任务（级联清理子命令），避免把任务子命令当独立历史删掉后留下空任务。
        await db.ServerTasks
            .Where(x => x.CreatedAt < commandCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        await db.ServerCommands
            .Where(x => x.RequestedAt < commandCutoff && x.TaskId == null)
            .ExecuteDeleteAsync(cancellationToken);

        await db.ServerFileTransfers
            .Where(x => x.StartedAt < transferCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        await db.ServerTerminalSessions
            .Where(x => x.Status == ServerTerminalStatuses.Closed
                        && (x.EndedAt ?? x.OpenedAt) < terminalCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        // 台账删除成功后再清理录制文件；单个文件删除失败只记录，不中断其余清理。
        foreach (var terminal in terminals)
        {
            try
            {
                if (!recordings.TryDelete(terminal.ServerId, terminal.Id))
                {
                    logger.LogWarning(
                        "终端录制文件清理失败，已删除台账：server={ServerId} session={SessionId}。",
                        terminal.ServerId,
                        terminal.Id);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "终端录制文件清理异常，已删除台账：server={ServerId} session={SessionId}。",
                    terminal.ServerId,
                    terminal.Id);
            }
        }

        await db.AlertEvents
            .Where(x => x.ResolvedAt != null && x.ResolvedAt < alertCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        await db.AgentUpdateJobs
            .Where(x => x.Status != AgentUpdateJobStatuses.Running && x.CreatedAt < updateCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        // 保留策略独立于写入模式：即使当前写 Observer，也要清理遗留的 PostgreSQL 遥测分区。
        await DropPartitionsAsync(db, "server_metric_samples", rawCutoff, cancellationToken);
        await DropPartitionsAsync(db, "server_metric_rollups", rollupCutoff, cancellationToken);

        // 软删服务器保留 7 天后清理指标样本；证书与其余台账在下方继续清理。
        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM server.server_metric_samples samples
            WHERE EXISTS (
                SELECT 1 FROM server.servers servers
                WHERE servers.id = samples.server_id
                  AND servers.deleted_at IS NOT NULL
                  AND servers.deleted_at < @cutoff
            )
            """,
            new[] { new Npgsql.NpgsqlParameter("cutoff", deletedCutoff) },
            cancellationToken);

        // 平台审计（platform.audit_events）由平台统一治理，服务器保留策略不得跨模块删除。

        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM server.agent_certificates certificates
            WHERE EXISTS (
                SELECT 1 FROM server.servers servers
                WHERE servers.id = certificates.server_id
                  AND servers.deleted_at IS NOT NULL
                  AND servers.deleted_at < @cutoff
            )
            """,
            new[] { new Npgsql.NpgsqlParameter("cutoff", deletedCutoff) },
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM server.server_inventory_snapshots snapshots
            WHERE NOT EXISTS (
                SELECT 1 FROM server.servers servers
                WHERE servers.id = snapshots.server_id AND servers.deleted_at IS NULL
            )
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM server.server_agents agents
            WHERE NOT EXISTS (
                SELECT 1 FROM server.servers servers
                WHERE servers.id = agents.server_id AND servers.deleted_at IS NULL
            )
            """,
            cancellationToken);
    }

    /// <summary>按分区名日期删除过期分区；分区名固定为 parent_pYYYYMMDD。</summary>
    private static Task DropPartitionsAsync(
        CardoDbContext db,
        string parent,
        DateTime cutoff,
        CancellationToken cancellationToken)
    {
        var boundary = cutoff.ToString("yyyyMMdd");
        var sql =
            "DO $$ DECLARE part text; BEGIN " +
            "FOR part IN SELECT child.relname FROM pg_class child " +
            "JOIN pg_inherits inheritance ON inheritance.inhrelid = child.oid " +
            "JOIN pg_class parent_class ON parent_class.oid = inheritance.inhparent " +
            "JOIN pg_namespace namespace ON namespace.oid = parent_class.relnamespace " +
            "WHERE namespace.nspname = 'server' AND parent_class.relname = '" + parent + "' " +
            "LOOP IF part < '" + parent + "_p" + boundary + "' THEN " +
            "EXECUTE format('DROP TABLE IF EXISTS server.%I', part); END IF; END LOOP; END $$;";

        return db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }
}
