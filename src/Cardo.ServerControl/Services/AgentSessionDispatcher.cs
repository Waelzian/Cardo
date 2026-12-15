using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>把代理流中的消息路由到挂起请求、流式订阅与业务服务。</summary>
public sealed class AgentSessionDispatcher(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<AgentSessionDispatcher> logger)
{
    public async Task DispatchAsync(
        AgentConnection connection,
        AgentMessage message,
        CancellationToken cancellationToken)
    {
        switch (message.PayloadCase)
        {
            case AgentMessage.PayloadOneofCase.Hello:
                await OnHelloAsync(connection, message.Hello, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.Inventory:
                await OnInventoryAsync(connection, message, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.CommandResult:
                connection.CompletePending(message.CommandResult.CommandId, message);
                await HandleCommandResultAsync(connection.ServerId, message.CommandResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.ContainerLogs:
                await connection.DeliverToStreamAsync(
                    message.ContainerLogs.RequestId,
                    message,
                    cancellationToken);
                if (message.ContainerLogs.Eof)
                {
                    connection.CompleteStream(message.ContainerLogs.RequestId);
                }

                break;

            case AgentMessage.PayloadOneofCase.TerminalOutput:
                await connection.DeliverToStreamAsync(
                    message.TerminalOutput.SessionId,
                    message,
                    cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.TerminalClosed:
                // 终端字节走 bulk；关闭通知仍走控制流，投递给对应的 bulk 流读端。
                connection.Bulk?.DeliverControl(message.TerminalClosed.SessionId, message);
                break;

            case AgentMessage.PayloadOneofCase.TerminalInputDropped:
                logger.LogDebug(
                    "终端 {SessionId} 因背压丢弃输入 {Count} 次。",
                    message.TerminalInputDropped.SessionId,
                    message.TerminalInputDropped.Count);
                break;

            case AgentMessage.PayloadOneofCase.FileList:
                connection.CompletePending(message.FileList.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.FileChunk:
                await connection.DeliverToStreamAsync(
                    message.FileChunk.TransferId,
                    message,
                    cancellationToken);
                if (message.FileChunk.Eof || !string.IsNullOrWhiteSpace(message.FileChunk.Error))
                {
                    connection.CompleteStream(message.FileChunk.TransferId);
                }

                break;

            case AgentMessage.PayloadOneofCase.FileOp:
                connection.CompletePending(message.FileOp.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.FileRead:
                connection.CompletePending(message.FileRead.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ProcessListResult:
                connection.CompletePending(message.ProcessListResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ServiceDetailResult:
                connection.CompletePending(message.ServiceDetailResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronListResult:
                connection.CompletePending(message.CronListResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronSaveResult:
                connection.CompletePending(message.CronSaveResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.CronDeleteResult:
                connection.CompletePending(message.CronDeleteResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.ContainerOpsResult:
                connection.CompletePending(message.ContainerOpsResult.RequestId, message);
                break;

            case AgentMessage.PayloadOneofCase.AgentUpdateResult:
                await OnUpdateResultAsync(connection.ServerId, message.AgentUpdateResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.AppPlanResult:
                await OnAppPlanResultAsync(connection.ServerId, message.AppPlanResult, cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.AppInspectionResult:
                connection.CompletePending(message.AppInspectionResult.RequestId, message);
                await OnAppInspectionResultAsync(
                    connection.ServerId,
                    message.AppInspectionResult,
                    cancellationToken);
                break;

            case AgentMessage.PayloadOneofCase.ConfigApplied:
                if (message.ConfigApplied.ConfigVersion >= connection.ConfigVersion)
                {
                    connection.ConfigVersion = message.ConfigApplied.ConfigVersion;
                }

                break;

            case AgentMessage.PayloadOneofCase.AgentError:
                logger.LogWarning(
                    "代理上报错误 {Code}（{RequestId}）：{Message}",
                    message.AgentError.Code,
                    message.AgentError.RequestId,
                    message.AgentError.Message);

                // 下载/日志等 bulk 流没有挂起请求，按 requestId 立即终止对应流。
                connection.Bulk?.FailStream(
                    message.AgentError.RequestId,
                    string.IsNullOrWhiteSpace(message.AgentError.Code)
                        ? "agent_error"
                        : message.AgentError.Code,
                    string.IsNullOrWhiteSpace(message.AgentError.Message)
                        ? "服务器代理上报错误。"
                        : message.AgentError.Message);

                connection.CompletePending(
                    message.AgentError.RequestId,
                    message);
                break;
        }
    }

    private async Task OnHelloAsync(
        AgentConnection connection,
        SessionHello hello,
        CancellationToken cancellationToken)
    {
        if (hello.ProtocolVersion < 2)
        {
            await connection.SendAsync(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = "unsupported_version" },
            }, cancellationToken);
            connection.RequestAbort?.Invoke();
            return;
        }

        if (hello.Roles.Count > 0
            && !hello.Roles.Contains("server", StringComparer.OrdinalIgnoreCase))
        {
            await connection.SendAsync(new ServerMessage
            {
                SessionTerminate = new SessionTerminate { Reason = "role_mismatch" },
            }, cancellationToken);
            connection.RequestAbort?.Invoke();
            return;
        }

        connection.Peer = new ServerAgentPeer(
            hello.AgentVersion,
            hello.Os,
            hello.Arch,
            hello.Capabilities.ToList());

        var readOnly = true;
        var filesEnabled = false;
        var terminalEnabled = false;
        var configVersion = 1UL;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var server = await db.Servers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == connection.ServerId && x.DeletedAt == null, cancellationToken);

            if (server is not null)
            {
                readOnly = server.ReadOnly || server.Status != Data.Entities.ServerStatuses.Active;
                filesEnabled = server.FilesEnabled;
                terminalEnabled = server.TerminalEnabled;
                configVersion = Math.Max(1, (ulong)server.UpdatedAt.ToUnixTimeMilliseconds());
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "读取服务器 {ServerId} 会话配置失败，按只读下发。", connection.ServerId);
        }

        connection.ConfigVersion = configVersion;

        string updatePublicKey;
        await using (var keyScope = scopeFactory.CreateAsyncScope())
        {
            var keys = keyScope.ServiceProvider.GetRequiredService<AgentUpdateKeyService>();
            updatePublicKey = (await keys.GetAsync(cancellationToken)).PublicKeyBase64;
        }

        await connection.SendAsync(new ServerMessage
        {
            Ack = new SessionAck
            {
                ServerTimeUnix = clock.UtcNow.ToUnixTimeSeconds(),
                ReadOnly = readOnly,
                FilesEnabled = filesEnabled,
                TerminalEnabled = terminalEnabled,
                ConfigVersion = configVersion,
                UpdatePublicKey = updatePublicKey,
                ProtocolVersion = 3,
            },
        }, cancellationToken);

        await using (var updateScope = scopeFactory.CreateAsyncScope())
        {
            var updates = updateScope.ServiceProvider.GetRequiredService<AgentUpdateService>();
            await updates.HandleHelloAsync(connection.ServerId, hello.AgentVersion, cancellationToken);
        }

        await using var commandScope = scopeFactory.CreateAsyncScope();
        var commands = commandScope.ServiceProvider.GetRequiredService<ServerCommandService>();
        await commands.DispatchQueuedAsync(connection.ServerId, cancellationToken);

        // 应用部署与命令一样在 Hello 后补发；Apps 未装配时桥接器不存在。
        if (commandScope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
        {
            try
            {
                await bridge.ResumeAsync(connection.ServerId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "恢复服务器 {ServerId} 的待执行应用部署失败。", connection.ServerId);
            }
        }
    }

    private async Task OnInventoryAsync(
        AgentConnection connection,
        AgentMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var inventory = scope.ServiceProvider.GetRequiredService<ServerInventoryService>();
            await inventory.SaveAsync(connection.ServerId, message.Inventory, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "写入服务器 {ServerId} 库存快照失败。", connection.ServerId);
        }

        if (!string.IsNullOrWhiteSpace(message.Inventory.RequestId))
        {
            connection.CompletePending(message.Inventory.RequestId, message);
        }
    }

    private async Task OnUpdateResultAsync(
        Guid serverId,
        AgentUpdateResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var updates = scope.ServiceProvider.GetRequiredService<AgentUpdateService>();
            await updates.HandleResultAsync(
                serverId,
                result.ReleaseId,
                result.Success,
                result.Error,
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写服务器 {ServerId} 的 Agent 更新结果失败。", serverId);
        }
    }

    private async Task HandleCommandResultAsync(
        Guid serverId,
        CommandResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var commands = scope.ServiceProvider.GetRequiredService<ServerCommandService>();
            await commands.HandleResultAsync(serverId, result, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写命令 {CommandId} 结果失败。", result.CommandId);
        }
    }

    private async Task OnAppPlanResultAsync(
        Guid serverId,
        AppPlanResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
            {
                await bridge.HandlePlanResultAsync(serverId, result, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写应用部署操作 {OperationId} 结果失败。", result.OperationId);
        }
    }

    private async Task OnAppInspectionResultAsync(
        Guid serverId,
        AppInspectionResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
            {
                await bridge.HandleInspectionResultAsync(serverId, result, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写应用部署 {DeploymentId} 检查结果失败。", result.DeploymentId);
        }
    }
}
