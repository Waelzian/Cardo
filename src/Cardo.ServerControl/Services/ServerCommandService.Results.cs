using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerCommandSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerCommandService
{
    /// <summary>代理重连后补发排队命令。</summary>
    public Task DispatchQueuedAsync(Guid serverId, CancellationToken cancellationToken)
        => dispatcher.DispatchQueuedAsync(serverId, cancellationToken);

    public async Task HandleResultAsync(
        Guid serverId,
        CommandResult result,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(result.CommandId, out var commandId))
        {
            return;
        }

        // 结果必须绑定上报连接与 running 状态；否则拒绝改写，避免伪造或重放终态。
        var command = await db.ServerCommands.FirstOrDefaultAsync(
            x => x.Id == commandId
                 && x.ServerId == serverId
                 && x.Status == ServerCommandStatuses.Running,
            cancellationToken);

        if (command is null)
        {
            return;
        }

        var now = clock.UtcNow;
        var lower = command.StartedAt ?? command.RequestedAt;
        var reported = result.CompletedAtUnix > 0
            ? DateTimeOffset.FromUnixTimeSeconds(result.CompletedAtUnix)
            : now;
        var completedAt = reported < lower ? lower : reported > now ? now : reported;

        command.Status = result.Success
            ? ServerCommandStatuses.Succeeded
            : ServerCommandStatuses.Failed;
        var errorCode = result.ErrorCode?.Trim();
        command.ExitCode = result.ExitCode;
        var output = result.Output ?? string.Empty;
        var outputTruncated = result.Truncated || output.Length > MaxOutputLength;
        command.Output = Trim(output, MaxOutputLength);
        if (outputTruncated && !string.IsNullOrEmpty(command.Output)
            && !command.Output.EndsWith("…(输出已截断)", StringComparison.Ordinal))
        {
            command.Output += "\n…(输出已截断)";
        }

        command.Error = Trim(
            string.IsNullOrEmpty(errorCode)
                ? result.Error
                : string.IsNullOrWhiteSpace(result.Error)
                    ? errorCode
                    : $"[{errorCode}] {result.Error}",
            MaxOutputLength);
        command.CompletedAt = completedAt;
        command.UpdatedAt = now;

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.command.completed",
                command.ApprovedByUserId ?? command.RequestedByUserId,
                command.ApprovedByName ?? command.RequestedByName,
                "server",
                command.ServerId.ToString(),
                JsonSerializer.Serialize(new { command.Id, command.Action, command.Status, command.ExitCode }),
                null,
                cancellationToken,
                actorType: "agent",
                result: result.Success ? "success" : "failure");

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // 对账或人工操作已先一步收敛该命令，保留既有终态。
        }

        // 终态释放了任务并发槽位：立即补发该任务跨服务器的排队命令，再补发本服务器队列。
        if (command.TaskId is { } taskId)
        {
            try
            {
                await dispatcher.DispatchTaskQueuedAsync(taskId, CancellationToken.None);
            }
            catch (Exception)
            {
                // 补发失败由后台泵重试，不影响命令终态。
            }
        }

        try
        {
            await dispatcher.DispatchQueuedAsync(serverId, CancellationToken.None);
        }
        catch (Exception)
        {
            // 补发失败由后台泵重试，不影响命令终态。
        }
    }

    private async Task<ServerNode> GetServerAsync(Guid serverId, CancellationToken cancellationToken)
        => await db.Servers.FirstOrDefaultAsync(
               x => x.Id == serverId && x.DeletedAt == null,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("服务器");

    private async Task EnsureServerAsync(Guid serverId, CancellationToken cancellationToken)
        => _ = await GetServerAsync(serverId, cancellationToken);

    private async Task<ServerCommand> GetCommandAsync(
        Guid serverId,
        Guid commandId,
        CancellationToken cancellationToken)
        => await db.ServerCommands.FirstOrDefaultAsync(
               x => x.Id == commandId && x.ServerId == serverId,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("命令");

    private static string? NormalizeIdempotencyKey(string? value)
    {
        var key = (value ?? string.Empty).Trim();

        if (key.Length == 0)
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "Idempotency-Key",
                "创建命令必须提供 Idempotency-Key。");
        }

        if (key.Length > 64)
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "Idempotency-Key",
                "幂等键长度不能超过 64 个字符。");
        }

        return key;
    }

    private static string NormalizeTarget(string action, string? target)
    {
        var value = (target ?? string.Empty).Trim();

        if (string.Equals(action, ServerActions.ProcessSignal, StringComparison.Ordinal))
        {
            if (!int.TryParse(value, out var pid) || pid <= 1)
            {
                throw BusinessErrorException.InvalidField(
                    "command_target_invalid",
                    "target",
                    "进程信号的目标必须是大于 1 的 PID。");
            }

            return pid.ToString();
        }

        return string.Equals(action, ServerActions.SyncInventory, StringComparison.Ordinal)
               && value.Length == 0
            ? "host"
            : RequireTarget(value);
    }
}
