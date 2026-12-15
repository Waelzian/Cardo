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
public sealed partial class TerminalSocketBridge(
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

}
