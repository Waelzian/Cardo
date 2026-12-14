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

/// <summary>
/// WebSocket ↔ Session 双向桥接，并把终端输出实时写入 asciicast v2。
/// 空闲超时由输入与输出两个方向共同重置；退出原因单独记录，避免长任务被误杀或审计失真。
/// </summary>
public sealed class TerminalSocketBridge(
    ServerAgentSessionHub hub,
    TerminalRecordingService recordings,
    ServerConcurrencyLimiter limiter,
    IServiceScopeFactory scopeFactory,
    IOptions<ServerRecordingOptions> options,
    IClock clock,
    ILogger<TerminalSocketBridge> logger)
{
    private const string IdleTimeout = "idle_timeout";

    public async Task RunAsync(
        HttpContext context,
        ServerTerminalSession session,
        string? subProtocol,
        CancellationToken cancellationToken)
    {
        var key = session.Id.ToString("N");

        using var lease = await limiter.AcquireTerminalAsync(session.ServerId, cancellationToken);
        using var socket = await context.WebSockets.AcceptWebSocketAsync(subProtocol);

        BulkStream stream;
        try
        {
            stream = await hub.OpenBulkStreamAsync(
                session.ServerId,
                key,
                BulkStreamTypes.Terminal,
                new ServerMessage
                {
                    TerminalOpen = new TerminalOpen
                    {
                        SessionId = key,
                        Shell = session.Shell,
                        Cols = session.Cols,
                        Rows = session.Rows,
                        ContainerId = session.ContainerId ?? string.Empty,
                        User = session.ContainerUser ?? string.Empty,
                    },
                },
                cancellationToken);
        }
        catch (Exception)
        {
            await CloseQuietlyAsync(socket, WebSocketCloseStatus.PolicyViolation, "agent offline");
            return;
        }

        var timeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400));

        TerminalRecordingWriter recording;
        try
        {
            recording = recordings.Start(session.ServerId, session.Id, session.Cols, session.Rows);
        }
        catch (Exception ex)
        {
            // 磁盘满等异常发生在 try 之外会把已注册的 bulk 流泄漏到连接断开。
            logger.LogError(ex, "启动终端录制失败：{SessionId}", session.Id);
            hub.CloseStream(session.ServerId, key, stream);
            await CloseQuietlyAsync(socket, WebSocketCloseStatus.InternalServerError, "recording unavailable");
            return;
        }

        await using var recordingScope = recording;
        using var idle = new CancellationTokenSource();
        idle.CancelAfter(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, idle.Token);

        var agentClosed = false;
        var clientClosed = false;
        var error = (string?)null;
        string? exitReason = null;

        try
        {
            var outputTask = PumpAgentAsync(socket, stream, recording, idle, timeout, linked.Token);
            var inputTask = PumpClientAsync(socket, session, key, stream, idle, timeout, linked.Token);

            var completed = await Task.WhenAny(outputTask, inputTask);
            if (completed == outputTask)
            {
                try
                {
                    await outputTask;
                    agentClosed = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    error = ex.GetBaseException().Message;
                }
            }
            else
            {
                clientClosed = await inputTask;
            }

            linked.Cancel();
            await AwaitQuietlyAsync(completed == outputTask ? inputTask : outputTask);
        }
        catch (OperationCanceledException)
        {
            // 空闲超时或请求取消，统一在 finally 判定原因。
        }
        catch (WebSocketException)
        {
            exitReason = "socket_closed";
        }
        catch (Exception ex)
        {
            error = ex.GetBaseException().Message;
        }
        finally
        {
            exitReason ??= ResolveExitReason(idle, agentClosed, clientClosed, cancellationToken);

            await SendCloseQuietlyAsync(session.ServerId, key, exitReason);
            hub.CloseStream(session.ServerId, key, stream);

            var result = await FinishRecordingAsync(recording);
            await PersistAsync(session, result, exitReason, error);

            await CloseQuietlyAsync(socket, WebSocketCloseStatus.NormalClosure, "closed");
        }
    }

    private static async Task PumpAgentAsync(
        WebSocket socket,
        BulkStream stream,
        TerminalRecordingWriter recording,
        CancellationTokenSource idle,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var outputTask = PumpOutputAsync(socket, stream, recording, idle, timeout, cancellationToken);
        var controlTask = PumpControlAsync(socket, stream.ControlReader, cancellationToken);

        var completed = await Task.WhenAny(outputTask, controlTask);
        await completed;
    }

    private static async Task PumpOutputAsync(
        WebSocket socket,
        BulkStream stream,
        TerminalRecordingWriter recording,
        CancellationTokenSource idle,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        await foreach (var chunk in stream.ReadAsync(cancellationToken))
        {
            switch (chunk.Kind)
            {
                case BulkEventKind.Data:
                    if (chunk.Data.Length == 0)
                    {
                        continue;
                    }

                    // 有输出也算活跃，重置空闲计时，避免 tail -f 之类的会话被误杀。
                    idle.CancelAfter(timeout);
                    await recording.WriteOutputAsync(chunk.Data, cancellationToken);

                    if (socket.State == WebSocketState.Open)
                    {
                        await socket.SendAsync(
                            chunk.Data,
                            WebSocketMessageType.Binary,
                            true,
                            cancellationToken);
                    }

                    break;

                case BulkEventKind.End:
                    return;

                case BulkEventKind.Error:
                    throw BulkErrorMapper.ToException(chunk.ErrorCode, chunk.ErrorMessage);
            }
        }
    }

    private static async Task PumpControlAsync(
        WebSocket socket,
        ChannelReader<AgentMessage> control,
        CancellationToken cancellationToken)
    {
        await foreach (var message in control.ReadAllAsync(cancellationToken))
        {
            if (message.PayloadCase == AgentMessage.PayloadOneofCase.TerminalClosed)
            {
                await SendCloseAsync(socket, message.TerminalClosed, cancellationToken);
                return;
            }
        }
    }

    private async Task<bool> PumpClientAsync(
        WebSocket socket,
        ServerTerminalSession session,
        string key,
        BulkStream stream,
        CancellationTokenSource idle,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        while (socket.State == WebSocketState.Open)
        {
            using var frame = await ReceiveAsync(socket, cancellationToken);
            if (frame is null)
            {
                return false;
            }

            idle.CancelAfter(timeout);

            var close = frame.Type == WebSocketMessageType.Text
                ? await HandleTextAsync(hub, session.ServerId, stream, key, frame.Data, cancellationToken)
                : await TryPongAsync(socket, frame.Data, cancellationToken)
                    ? false
                    : await HandleBinaryAsync(hub, session.ServerId, stream, key, frame.Data, cancellationToken);

            if (close)
            {
                return true;
            }
        }

        return false;
    }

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

            if (row is not null)
            {
                row.Status = ServerTerminalStatuses.Closed;
                row.EndedAt = clock.UtcNow;
                row.BytesRecorded = result.Bytes;
                row.RecordingSha256 = result.Sha256;
                row.LastError = error ?? (result.Truncated ? "录制达到上限，已截断。" : null);
                row.CloseReason = exitReason;
                await db.SaveChangesAsync();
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
                CancellationToken.None);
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
