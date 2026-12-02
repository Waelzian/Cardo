using Cardo.Agent.V1;
using Cardo.Data;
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
                await connection.DeliverToStreamAsync(
                    message.TerminalClosed.SessionId,
                    message,
                    cancellationToken);
                connection.CompleteStream(message.TerminalClosed.SessionId);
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
        }
    }

    private async Task OnHelloAsync(
        AgentConnection connection,
        SessionHello hello,
        CancellationToken cancellationToken)
    {
        connection.Peer = new ServerAgentPeer(
            hello.AgentVersion,
            hello.Os,
            hello.Arch,
            hello.Capabilities.ToList());

        var readOnly = true;
        var filesEnabled = false;
        var terminalEnabled = false;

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
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "读取服务器 {ServerId} 会话配置失败，按只读下发。", connection.ServerId);
        }

        await connection.SendAsync(new ServerMessage
        {
            Ack = new SessionAck
            {
                ServerTimeUnix = clock.UtcNow.ToUnixTimeSeconds(),
                ReadOnly = readOnly,
                FilesEnabled = filesEnabled,
                TerminalEnabled = terminalEnabled,
            },
        }, cancellationToken);

        await using var commandScope = scopeFactory.CreateAsyncScope();
        var commands = commandScope.ServiceProvider.GetRequiredService<ServerCommandService>();
        await commands.DispatchQueuedAsync(connection.ServerId, cancellationToken);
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
}
