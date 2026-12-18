using System.Net.WebSockets;
using Cardo.Agent.V1;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// WebSocket ↔ Session 双向桥接，并把终端输出实时写入 asciicast v2。
/// 空闲超时只由真实输入与输出重置；所有 WebSocket 发送经同一串行门，避免并发发送破坏帧序。
/// </summary>
public sealed partial class TerminalSocketBridge(
    ServerAgentSessionHub hub,
    TerminalRecordingService recordings,
    ServerConcurrencyLimiter limiter,
    TerminalSessionTracker tracker,
    IServiceScopeFactory scopeFactory,
    IOptions<ServerRecordingOptions> options,
    IClock clock,
    ILogger<TerminalSocketBridge> logger)
{
    private const string IdleTimeout = "idle_timeout";

    private readonly SemaphoreSlim _sendGate = new(1, 1);

    public async Task RunAsync(
        HttpContext context,
        ServerTerminalSession session,
        string? subProtocol,
        CancellationToken cancellationToken,
        IDisposable? lease = null)
    {
        var key = session.Id.ToString("N");
        var remoteIp = context.Connection.RemoteIpAddress?.ToString();

        using var leaseScope = lease
            ?? (await limiter.AcquireTerminalAsync(session.ServerId, cancellationToken));

        WebSocket socket;
        try
        {
            socket = await context.WebSockets.AcceptWebSocketAsync(subProtocol);
        }
        catch (Exception ex)
        {
            await PersistOpenFailureAsync(session, "websocket_accept_failed", ex, remoteIp);
            throw;
        }

        using var socketScope = socket;
        tracker.Register(session.Id);

        try
        {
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
            catch (Exception ex)
            {
                await PersistOpenFailureAsync(session, "agent_unavailable", ex, remoteIp);
                await CloseQuietlyAsync(socket, WebSocketCloseStatus.PolicyViolation, "agent offline");
                return;
            }

            TerminalRecordingWriter recording;
            try
            {
                recording = recordings.Start(session.ServerId, session.Id, session.Cols, session.Rows);
            }
            catch (Exception ex)
            {
                // 磁盘满等异常发生在 try 之外会把已注册的 bulk 流泄漏到连接断开。
                logger.LogError(ex, "启动终端录制失败：{SessionId}", session.Id);
                CloseStreamQuietly(session.ServerId, key, stream);
                await PersistOpenFailureAsync(session, "recording_unavailable", ex, remoteIp);
                await CloseQuietlyAsync(socket, WebSocketCloseStatus.InternalServerError, "recording unavailable");
                return;
            }

            await using var recordingScope = recording;

            var timeout = TimeSpan.FromSeconds(
                Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400));
            using var idle = new CancellationTokenSource();
            idle.CancelAfter(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, idle.Token);

            var exitState = new TerminalExitState();
            var clientClosed = false;
            string? error = null;

            var agentTask = PumpAgentAsync(
                socket,
                stream,
                recording,
                session.Id,
                idle,
                timeout,
                linked,
                exitState);
            var clientTask = PumpClientAsync(socket, session, key, stream, idle, timeout, linked.Token);

            var completed = await Task.WhenAny(agentTask, clientTask);
            Exception? failure = null;

            if (completed == agentTask)
            {
                failure = await ObserveAsync(agentTask);
                linked.Cancel();
                try
                {
                    clientClosed = await clientTask;
                }
                catch (OperationCanceledException)
                {
                    // 主动取消客户端读取。
                }
                catch (Exception ex)
                {
                    failure ??= ex;
                }
            }
            else
            {
                try
                {
                    clientClosed = await clientTask;
                }
                catch (OperationCanceledException)
                {
                    // 空闲超时或请求取消。
                }
                catch (Exception ex)
                {
                    failure ??= ex;
                }

                linked.Cancel();
                failure ??= await ObserveAsync(agentTask);
            }

            if (failure is not null && failure is not WebSocketException)
            {
                error = failure.GetBaseException().Message;
            }

            var exitReason = ResolveExitReason(
                idle,
                exitState.AgentClosed,
                clientClosed,
                cancellationToken);

            await SendCloseQuietlyAsync(session.ServerId, key, exitReason);
            CloseStreamQuietly(session.ServerId, key, stream);

            var result = await FinishRecordingAsync(recording);
            var (lastError, failed) = ResolveOutcome(result, error, exitState);
            await PersistAsync(
                session,
                result,
                exitReason,
                lastError,
                exitState.ExitCode,
                exitState.AgentReason,
                failed,
                remoteIp);

            await CloseQuietlyAsync(socket, WebSocketCloseStatus.NormalClosure, "closed");
        }
        finally
        {
            tracker.Unregister(session.Id);
        }
    }

    private sealed class TerminalExitState
    {
        public bool AgentClosed;

        public int? ExitCode;

        public string? AgentReason;
    }
}
