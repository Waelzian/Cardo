using Cardo.Data;
using Cardo.Data.Entities;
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
    IClock clock,
    ILogger<ServerRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(options.Value.IntervalMinutes, 5, 1440));
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                await CleanupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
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

        var tokens = await db.ServerEnrollmentTokens
            .CountAsync(x => x.ExpiresAt < now || x.UsedAt != null, cancellationToken);

        var commands = await db.ServerCommands
            .CountAsync(x => x.RequestedAt < commandCutoff, cancellationToken);

        var transfers = await db.ServerFileTransfers
            .CountAsync(x => x.StartedAt < transferCutoff, cancellationToken);

        var terminals = await db.ServerTerminalSessions
            .Where(x => x.OpenedAt < transferCutoff)
            .Select(x => new { x.ServerId, x.Id })
            .ToListAsync(cancellationToken);

        logger.LogInformation(
            "保留清理（{Mode}）：token {Tokens}、命令 {Commands}、传输 {Transfers}、终端 {Terminals}。",
            dryRun ? "DryRun" : "执行",
            tokens,
            commands,
            transfers,
            terminals.Count);

        if (dryRun)
        {
            return;
        }

        await db.ServerEnrollmentTokens
            .Where(x => x.ExpiresAt < now || x.UsedAt != null)
            .ExecuteDeleteAsync(cancellationToken);

        await db.ServerCommands
            .Where(x => x.RequestedAt < commandCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        await db.ServerFileTransfers
            .Where(x => x.StartedAt < transferCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        foreach (var terminal in terminals)
        {
            recordings.Delete(terminal.ServerId, terminal.Id);
        }

        await db.ServerTerminalSessions
            .Where(x => x.OpenedAt < transferCutoff)
            .ExecuteDeleteAsync(cancellationToken);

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
}
