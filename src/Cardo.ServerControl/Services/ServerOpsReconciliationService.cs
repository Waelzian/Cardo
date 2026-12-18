using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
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
/// 运行期按超时把长期停留在中间态的记录收敛为终态，全部写入失败审计。
/// </summary>
public sealed class ServerOpsReconciliationService(
    IServiceScopeFactory scopeFactory,
    ServerAgentSessionHub hub,
    TerminalSessionTracker sessionTracker,
    IOptions<ServerRecordingOptions> options,
    BackgroundServiceHealthRegistry backgroundHealth,
    IClock clock,
    ILogger<ServerOpsReconciliationService> logger) : BackgroundService
{
    private const int BatchSize = 200;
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
            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
            var now = clock.UtcNow;

            var commandTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.CommandRunningTimeoutSeconds, 30, 86400));
            var approvalExpiry = TimeSpan.FromHours(
                Math.Clamp(options.Value.PendingApprovalExpiryHours, 1, 24 * 30));
            var queuedExpiry = TimeSpan.FromHours(
                Math.Clamp(options.Value.QueuedCommandExpiryHours, 1, 24 * 30));
            var transferTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.TransferPendingTimeoutSeconds, 60, 86400 * 7));
            var terminalTimeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400) * 2.0);

            var commandCutoff = startup ? now : now - commandTimeout;
            var approvalCutoff = now - approvalExpiry;
            var queuedCutoff = now - queuedExpiry;
            var transferCutoff = startup ? now : now - transferTimeout;
            var terminalCutoff = startup ? now : now - terminalTimeout;

            var runningNote = startup
                ? "面板重启，运行中的命令已收敛为失败。"
                : "命令运行超时，已由对账任务收敛。";

            var expiredPending = await db.ServerCommands
                .Where(x => x.Status == ServerCommandStatuses.PendingApproval
                            && x.RequestedAt < approvalCutoff)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            var expiredQueued = await db.ServerCommands
                .Where(x => x.Status == ServerCommandStatuses.Queued
                            && (x.ApprovedAt ?? x.RequestedAt) < queuedCutoff)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            var timedOutRunning = await db.ServerCommands
                .Where(x => x.Status == ServerCommandStatuses.Running && x.StartedAt < commandCutoff)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            foreach (var command in expiredPending)
            {
                ServerCommandService.MarkCancelled(command, "审批超时已过期。", now);
            }

            foreach (var command in expiredQueued)
            {
                ServerCommandService.MarkCancelled(command, "排队超时已过期。", now);
            }

            foreach (var command in timedOutRunning)
            {
                ServerCommandService.MarkCancelled(command, runningNote, now);
            }

            var transfers = await db.ServerFileTransfers
                .Where(x => x.Status == ServerFileTransferStatuses.Pending && x.StartedAt < transferCutoff)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            var transferNote = startup
                ? "面板重启，未完成的传输已收敛为失败。"
                : "传输长时间未完成，已由对账任务收敛。";
            foreach (var transfer in transfers)
            {
                transfer.Status = ServerFileTransferStatuses.Failed;
                transfer.Error = transferNote;
                transfer.CompletedAt = now;
            }

            var terminalIds = await db.ServerTerminalSessions
                .Where(x => x.Status == ServerTerminalStatuses.Open && x.OpenedAt < terminalCutoff)
                .OrderBy(x => x.OpenedAt)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            var inactiveTerminalIds = terminalIds
                .Where(id => !sessionTracker.IsActive(id))
                .Take(BatchSize)
                .ToList();
            var terminals = inactiveTerminalIds.Count == 0
                ? new List<ServerTerminalSession>()
                : await db.ServerTerminalSessions
                    .Where(x => inactiveTerminalIds.Contains(x.Id)
                                && x.Status == ServerTerminalStatuses.Open)
                    .ToListAsync(cancellationToken);
            var terminalNote = startup
                ? "面板重启，未关闭的终端会话已收敛。"
                : "终端会话长时间无收尾，已由对账任务收敛。";
            foreach (var terminal in terminals)
            {
                terminal.Status = ServerTerminalStatuses.Closed;
                terminal.CloseReason = "reconciled";
                terminal.LastError = terminalNote;
                terminal.EndedAt = now;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            foreach (var command in expiredPending.Concat(expiredQueued).Concat(timedOutRunning))
            {
                await audit.WriteAsync(
                    "server.command.completed",
                    command.RequestedByUserId,
                    command.RequestedByName,
                    "server",
                    command.ServerId.ToString(),
                    JsonSerializer.Serialize(new
                    {
                        command.Id,
                        command.Action,
                        command.Target,
                        command.Status,
                        source = "reconciliation",
                        reason = command.Reason,
                    }),
                    null,
                    cancellationToken,
                    actorType: "system",
                    result: "failure");
            }

            foreach (var transfer in transfers)
            {
                await audit.WriteAsync(
                    "server.file.transfer_reconciled",
                    transfer.RequestedByUserId,
                    transfer.RequestedByName,
                    "server",
                    transfer.ServerId.ToString(),
                    JsonSerializer.Serialize(new
                    {
                        transfer.Id,
                        transfer.Direction,
                        transfer.Path,
                        transfer.Status,
                        transfer.Error,
                    }),
                    null,
                    cancellationToken,
                    actorType: "system",
                    result: "failure");
            }

            foreach (var terminal in terminals)
            {
                await audit.WriteAsync(
                    "server.terminal.reconciled",
                    terminal.OpenedByUserId,
                    terminal.OpenedByName,
                    "server",
                    terminal.ServerId.ToString(),
                    JsonSerializer.Serialize(new
                    {
                        terminal.Id,
                        terminal.Shell,
                        terminal.CloseReason,
                        terminal.LastError,
                    }),
                    null,
                    cancellationToken,
                    actorType: "system",
                    result: "failure");
            }

            await transaction.CommitAsync(cancellationToken);

            // 提交成功后再通知代理取消仍在运行但已被对账判超时的命令。
            foreach (var command in timedOutRunning)
            {
                hub.TrySend(command.ServerId, new ServerMessage
                {
                    CancelRequest = new CancelRequest
                    {
                        RequestId = command.Id.ToString("N"),
                        Reason = "timeout",
                    },
                });
            }

            var commands = expiredPending.Count + expiredQueued.Count + timedOutRunning.Count;
            if (commands + transfers.Count + terminals.Count > 0)
            {
                logger.LogInformation(
                    "状态对账（{Mode}）：命令 {Commands}、传输 {Transfers}、终端 {Terminals}。",
                    startup ? "启动" : "运行期",
                    commands,
                    transfers.Count,
                    terminals.Count);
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
