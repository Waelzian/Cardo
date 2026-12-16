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
/// 命令/传输/终端三类状态的收敛任务：启动时清理上一次进程遗留的悬挂状态，
/// 运行期按超时把长期停留在中间态的记录收敛为终态，保证台账可信。
/// </summary>
public sealed class ServerOpsReconciliationService(
    IServiceScopeFactory scopeFactory,
    IOptions<ServerRecordingOptions> options,
    BackgroundServiceHealthRegistry backgroundHealth,
    IClock clock,
    ILogger<ServerOpsReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HealthValidity = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ReconcileAsync(startup: true, stoppingToken);

        using var timer = new PeriodicTimer(Interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ReconcileAsync(startup: false, stoppingToken);
        }
    }

    private async Task ReconcileAsync(bool startup, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var now = clock.UtcNow;

            var commandTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.CommandRunningTimeoutSeconds, 30, 86400));
            var transferTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.TransferPendingTimeoutSeconds, 60, 86400 * 7));
            var terminalTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400) * 2.0);

            var commandCutoff = startup ? now : now - commandTimeout;
            var transferCutoff = startup ? now : now - transferTimeout;
            var terminalCutoff = startup ? now : now - terminalTimeout;

            var convergenceNote = startup
                ? "面板重启，运行中的命令已收敛为失败。"
                : "命令运行超时，已由对账任务收敛。";

            var running = await db.ServerCommands
                .Where(x => x.Status == ServerCommandStatuses.Running && x.StartedAt < commandCutoff)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, ServerCommandStatuses.Failed)
                        // 收敛说明追加在申请原因之后，不覆盖申请人填写的依据。
                        .SetProperty(x => x.Reason, x => x.Reason == null || x.Reason == ""
                            ? convergenceNote
                            : x.Reason + "\n---\n" + convergenceNote)
                        .SetProperty(x => x.CompletedAt, now)
                        .SetProperty(x => x.UpdatedAt, now),
                    cancellationToken);

            var transfers = await db.ServerFileTransfers
                .Where(x => x.Status == ServerFileTransferStatuses.Pending && x.StartedAt < transferCutoff)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, ServerFileTransferStatuses.Failed)
                        .SetProperty(x => x.Error, startup
                            ? "面板重启，未完成的传输已收敛为失败。"
                            : "传输长时间未完成，已由对账任务收敛。")
                        .SetProperty(x => x.CompletedAt, now),
                    cancellationToken);

            var terminals = await db.ServerTerminalSessions
                .Where(x => x.Status == ServerTerminalStatuses.Open && x.OpenedAt < terminalCutoff)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, ServerTerminalStatuses.Closed)
                        .SetProperty(x => x.CloseReason, "reconciled")
                        .SetProperty(x => x.LastError, startup
                            ? "面板重启，未关闭的终端会话已收敛。"
                            : "终端会话长时间无收尾，已由对账任务收敛。")
                        .SetProperty(x => x.EndedAt, now),
                    cancellationToken);

            if (running + transfers + terminals > 0)
            {
                logger.LogInformation(
                    "状态对账（{Mode}）：命令 {Commands}、传输 {Transfers}、终端 {Terminals}。",
                    startup ? "启动" : "运行期",
                    running,
                    transfers,
                    terminals);
            }

            backgroundHealth.Report("server-ops-reconcile", true, null, HealthValidity);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 正常停止。
        }
        catch (Exception ex)
        {
            backgroundHealth.Report("server-ops-reconcile", false, ex.Message, HealthValidity);
            logger.LogError(ex, "状态对账任务执行失败。");
        }
    }
}
