using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.TerminalSocketProtocol;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSocketBridge
{
    private static string ResolveExitReason(
        CancellationTokenSource idle,
        bool agentClosed,
        bool clientClosed,
        CancellationToken cancellationToken)
    {
        if (idle.IsCancellationRequested)
        {
            return IdleTimeout;
        }

        if (agentClosed)
        {
            return "agent_closed";
        }

        if (clientClosed)
        {
            return "client_closed";
        }

        return cancellationToken.IsCancellationRequested ? "client_closed" : "socket_closed";
    }

    private static async Task<TerminalRecordingResult> FinishRecordingAsync(TerminalRecordingWriter recording)
    {
        try
        {
            return await recording.FinishAsync();
        }
        catch (IOException)
        {
            return new TerminalRecordingResult(0, string.Empty, false);
        }
    }

    private async Task PersistAsync(
        ServerTerminalSession session,
        TerminalRecordingResult result,
        string exitReason,
        string? error)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var row = await db.ServerTerminalSessions.FirstOrDefaultAsync(
                x => x.Id == session.Id);

            await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);

            if (row is not null)
            {
                row.Status = ServerTerminalStatuses.Closed;
                row.EndedAt = clock.UtcNow;
                row.BytesRecorded = result.Bytes;
                row.RecordingSha256 = result.Sha256;
                row.LastError = error ?? (result.Truncated ? "录制达到上限，已截断。" : null);
                row.CloseReason = exitReason;
                await db.SaveChangesAsync(CancellationToken.None);
            }

            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
            await audit.WriteAsync(
                "server.terminal.close",
                session.OpenedByUserId,
                session.OpenedByName,
                "server",
                session.ServerId.ToString(),
                JsonSerializer.Serialize(new
                {
                    session.Id,
                    result.Bytes,
                    result.Sha256,
                    result.Truncated,
                    exitReason,
                    error,
                }),
                null,
                CancellationToken.None,
                result: string.IsNullOrWhiteSpace(error) ? "success" : "failure");

            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "更新终端会话 {SessionId} 收尾状态失败，交由对账任务收敛。", session.Id);
        }
    }

    private async Task SendCloseQuietlyAsync(Guid serverId, string key, string reason)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        try
        {
            await hub.SendAsync(serverId, new ServerMessage
            {
                TerminalClose = new TerminalClose { SessionId = key, Reason = reason },
            }, timeout.Token);
        }
        catch (Exception ex) when (ex is BusinessErrorException or OperationCanceledException)
        {
            // 代理已离线或队列已满，会话会随连接断开在代理侧结束。
        }
    }

    private static async Task CloseQuietlyAsync(
        WebSocket socket,
        WebSocketCloseStatus status,
        string description)
    {
        if (socket.State != WebSocketState.Open)
        {
            return;
        }

        try
        {
            await socket.CloseAsync(status, description, CancellationToken.None);
        }
        catch (WebSocketException)
        {
            // 对端已断开。
        }
    }

    private static async Task AwaitQuietlyAsync(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception)
        {
            // 取消或断线由外层统一收尾。
        }
    }
}
