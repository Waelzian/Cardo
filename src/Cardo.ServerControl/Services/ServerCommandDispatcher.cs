using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>把排队命令下发给在线代理，并在下发前复核只读/停用状态。</summary>
public sealed partial class ServerCommandDispatcher(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    IOptions<ServerRecordingOptions> options,
    AuditEventWriter audit,
    IClock clock)
{
    private const int BatchSize = 20;

    private enum DispatchOutcome
    {
        Dispatched,
        Failed,
        Offline,
        Limited,
        Skipped,
    }

    // 控制面单实例：按任务串行化「计数 + 抢占」，保证并发上限严格生效。
    // 用引用计数回收，避免任务结束后 semaphore 永久驻留。
    private sealed class TaskGate
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int References { get; set; }
    }

    private static readonly object GateLock = new();
    private static readonly Dictionary<Guid, TaskGate> TaskGates = new();

    private static SemaphoreSlim RentGate(Guid taskId)
    {
        lock (GateLock)
        {
            if (!TaskGates.TryGetValue(taskId, out var gate))
            {
                gate = new TaskGate();
                TaskGates[taskId] = gate;
            }

            gate.References++;
            return gate.Semaphore;
        }
    }

    private static void ReturnGate(Guid taskId)
    {
        lock (GateLock)
        {
            if (!TaskGates.TryGetValue(taskId, out var gate))
            {
                return;
            }

            gate.References--;
            if (gate.References <= 0)
            {
                TaskGates.Remove(taskId);
            }
        }
    }

    /// <summary>重连补发：循环取到空，避免超过单批长度的命令永久排队。</summary>
    public async Task DispatchQueuedAsync(Guid serverId, CancellationToken cancellationToken)
    {
        while (true)
        {
            var commands = await db.ServerCommands
                .Where(x => x.ServerId == serverId && x.Status == ServerCommandStatuses.Queued)
                .OrderBy(x => x.RequestedAt)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);

            if (commands.Count == 0)
            {
                return;
            }

            var progressed = false;

            foreach (var command in commands)
            {
                // 每批每条都重新读取服务器状态，保证大批量下发期间只读/停用切换立即生效。
                var server = await db.Servers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == command.ServerId && x.DeletedAt == null,
                        cancellationToken);

                var outcome = await DispatchAsync(command, server, cancellationToken);
                if (outcome is DispatchOutcome.Dispatched or DispatchOutcome.Failed)
                {
                    progressed = true;
                }
                else if (outcome == DispatchOutcome.Offline)
                {
                    return;
                }
            }

            // 本批全部因并发上限/抢占失败而没有进展时退出，避免空转；单条失败不阻断后续命令。
            if (!progressed)
            {
                return;
            }

            if (commands.Count < BatchSize)
            {
                return;
            }
        }
    }

    /// <summary>批量任务释放并发槽位后立即跨服务器补发，避免只等 15s 泵。</summary>
    public Task DispatchTaskQueuedAsync(Guid taskId, CancellationToken cancellationToken)
        => DispatchTaskQueuedCoreAsync(db, hub, taskId, cancellationToken);

    public async Task DispatchAsync(ServerCommand command, CancellationToken cancellationToken)
    {
        var server = await db.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == command.ServerId && x.DeletedAt == null, cancellationToken);

        await DispatchAsync(command, server, cancellationToken);
    }

    private async Task<DispatchOutcome> DispatchAsync(
        ServerCommand command,
        ServerNode? server,
        CancellationToken cancellationToken)
    {
        if (server is null)
        {
            await FailAsync(command, "服务器已删除，命令取消。", cancellationToken);
            return DispatchOutcome.Failed;
        }

        if (!ServerActions.IsReadOnlyAllowed(command.Action)
            && (server.ReadOnly || server.Status != ServerStatuses.Active))
        {
            await FailAsync(command, "服务器已切换为只读或停用，命令取消。", cancellationToken);
            return DispatchOutcome.Failed;
        }

        var queuedSince = command.ApprovedAt ?? command.RequestedAt;
        var queuedExpiry = TimeSpan.FromHours(
            Math.Clamp(options.Value.QueuedCommandExpiryHours, 1, 24 * 30));
        if (queuedSince.Add(queuedExpiry) <= clock.UtcNow)
        {
            await FailAsync(command, "排队超时已过期。", cancellationToken);
            return DispatchOutcome.Failed;
        }

        if (!hub.IsOnline(command.ServerId))
        {
            // 状态本身表达“排队等待重连”，不要覆盖申请原因。
            command.Status = ServerCommandStatuses.Queued;
            command.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return DispatchOutcome.Offline;
        }

        var key = command.Id.ToString("N");
        var message = new ServerMessage
        {
            ExecuteCommand = new ExecuteCommand
            {
                CommandId = key,
                Action = command.Action,
                Target = command.Target,
                ApprovalId = key,
                AuditId = key,
                ParamsJson = command.ParametersJson ?? string.Empty,
            },
        };

        var now = clock.UtcNow;

        SemaphoreSlim? taskGate = null;
        Guid? gateTaskId = null;
        var gateAcquired = false;
        try
        {
            if (command.TaskId is { } taskId)
            {
                gateTaskId = taskId;
                taskGate = RentGate(taskId);
                await taskGate.WaitAsync(cancellationToken);
                gateAcquired = true;

                var running = await db.ServerCommands.CountAsync(
                    x => x.TaskId == taskId && x.Status == ServerCommandStatuses.Running,
                    cancellationToken);

                if (running >= ServerTaskLimits.MaxConcurrentCommands)
                {
                    return DispatchOutcome.Limited;
                }
            }

            // 条件更新抢占 queued → running：创建接口与后台补发可能同时到达，只有一个能拿到执行权。
            var claimed = await db.ServerCommands
                .Where(x => x.Id == command.Id && x.Status == ServerCommandStatuses.Queued)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, ServerCommandStatuses.Running)
                        .SetProperty(x => x.StartedAt, now)
                        .SetProperty(x => x.UpdatedAt, now),
                    cancellationToken);

            if (claimed == 0)
            {
                db.Entry(command).State = EntityState.Detached;
                return DispatchOutcome.Skipped;
            }

            // 受跟踪实体已被底层更新跳过，避免后续 SaveChanges 覆盖状态。
            command.Status = ServerCommandStatuses.Running;
            command.StartedAt = now;
            command.UpdatedAt = now;
            db.Entry(command).State = EntityState.Detached;
        }
        finally
        {
            if (gateTaskId is { } releasedTaskId)
            {
                if (gateAcquired)
                {
                    taskGate?.Release();
                }

                ReturnGate(releasedTaskId);
            }
        }

        try
        {
            await hub.SendAsync(command.ServerId, message, cancellationToken);
            return DispatchOutcome.Dispatched;
        }
        catch (BusinessErrorException)
        {
            // 连接在保存状态后断开：条件回退到 queued，等下一次重连补发，避免永久停在 running。
            await RevertToQueuedAsync(command);
            return DispatchOutcome.Offline;
        }
        catch (OperationCanceledException)
        {
            await RevertToQueuedAsync(command);
            throw;
        }
    }

    private Task RevertToQueuedAsync(ServerCommand command)
        => db.ServerCommands
            .Where(x => x.Id == command.Id && x.Status == ServerCommandStatuses.Running)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, ServerCommandStatuses.Queued)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                CancellationToken.None);

    private async Task FailAsync(ServerCommand command, string reason, CancellationToken cancellationToken)
    {
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = ServerCommandSupport.WithDecisionNote(command.Reason, reason);
        command.CompletedAt = clock.UtcNow;
        command.UpdatedAt = clock.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.completed",
            command.RequestedByUserId,
            command.RequestedByName,
            "server",
            command.ServerId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Status, reason }),
            null,
            cancellationToken,
            actorType: "system",
            result: "failure");

        await transaction.CommitAsync(cancellationToken);
    }
}
