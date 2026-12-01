using System.Net.WebSockets;
using System.Text.Json;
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

/// <summary>WebSocket ↔ Session 双向桥接，并把终端输出实时写入 asciicast v2。</summary>
public sealed class TerminalSocketBridge(
    ServerAgentSessionHub hub,
    TerminalRecordingService recordings,
    IServiceScopeFactory scopeFactory,
    IOptions<ServerRecordingOptions> options,
    IClock clock,
    ILogger<TerminalSocketBridge> logger)
{
    public async Task RunAsync(
        HttpContext context,
        ServerTerminalSession session,
        CancellationToken cancellationToken)
    {
        var key = session.Id.ToString("N");

        using var socket = await context.WebSockets.AcceptWebSocketAsync();

        AgentStream stream;
        try
        {
            stream = hub.OpenStream(session.ServerId, key, new ServerMessage
            {
                TerminalOpen = new TerminalOpen
                {
                    SessionId = key,
                    Shell = session.Shell,
                    Cols = session.Cols,
                    Rows = session.Rows,
                },
            });
        }
        catch (Exception)
        {
            try
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.PolicyViolation,
                    "agent offline",
                    CancellationToken.None);
            }
            catch (WebSocketException)
            {
                // 对端已断开。
            }

            return;
        }

        using var recording = recordings.Start(session.ServerId, session.Id, session.Cols, session.Rows);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var idle = new CancellationTokenSource();

        var exitReason = "client closed";
        var error = (string?)null;

        try
        {
            var outputTask = PumpAgentAsync(socket, stream, recording, linked.Token);
            var inputTask = PumpClientAsync(socket, session, key, idle, linked.Token);

            var completed = await Task.WhenAny(outputTask, inputTask);
            if (completed == outputTask && !outputTask.IsCompletedSuccessfully)
            {
                exitReason = "agent closed";
            }

            linked.Cancel();
            await AwaitQuietlyAsync(completed == outputTask ? inputTask : outputTask);
            await AwaitQuietlyAsync(outputTask);

            if (outputTask.IsFaulted)
            {
                error = outputTask.Exception?.GetBaseException().Message;
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            exitReason = "socket closed";
        }
        finally
        {
            hub.Send(session.ServerId, new ServerMessage
            {
                TerminalClose = new TerminalClose { SessionId = key, Reason = exitReason },
            });
            hub.CloseStream(session.ServerId, key, stream);
            stream.Complete();

            var result = recording.Finish();
            await PersistAsync(session, result, error);

            if (socket.State == WebSocketState.Open)
            {
                try
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "closed", CancellationToken.None);
                }
                catch (WebSocketException)
                {
                    // 对端已断开，无需再发关闭帧。
                }
            }
        }
    }

    private static async Task PumpAgentAsync(
        WebSocket socket,
        AgentStream stream,
        TerminalRecordingWriter recording,
        CancellationToken cancellationToken)
    {
        await foreach (var message in stream.Reader.ReadAllAsync(cancellationToken))
        {
            switch (message.PayloadCase)
            {
                case AgentMessage.PayloadOneofCase.TerminalOutput:
                {
                    var data = message.TerminalOutput.Data;
                    if (data.Length == 0)
                    {
                        continue;
                    }

                    recording.WriteOutput(data.Span);

                    if (socket.State == WebSocketState.Open)
                    {
                        await socket.SendAsync(
                            data.Memory,
                            WebSocketMessageType.Binary,
                            true,
                            cancellationToken);
                    }

                    break;
                }

                case AgentMessage.PayloadOneofCase.TerminalClosed:
                    await SendCloseAsync(socket, message.TerminalClosed, cancellationToken);
                    return;
            }
        }
    }

    private async Task PumpClientAsync(
        WebSocket socket,
        ServerTerminalSession session,
        string key,
        CancellationTokenSource idle,
        CancellationToken cancellationToken)
    {
        var timeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400));
        idle.CancelAfter(timeout);

        using var idleLinked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            idle.Token);

        while (socket.State == WebSocketState.Open)
        {
            var payload = await ReceiveAsync(socket, idleLinked.Token);
            if (payload is null)
            {
                return;
            }

            idle.CancelAfter(timeout);

            if (payload.Value.Type == WebSocketMessageType.Text)
            {
                if (await HandleTextAsync(hub, session.ServerId, key, payload.Value.Data))
                {
                    return;
                }

                continue;
            }

            hub.Send(session.ServerId, InputMessage(key, payload.Value.Data));
        }
    }

    private async Task PersistAsync(
        ServerTerminalSession session,
        TerminalRecordingResult result,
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
                row.LastError = error;
                await db.SaveChangesAsync();
            }

            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
            await audit.WriteAsync(
                "server.terminal.close",
                session.OpenedByUserId,
                session.OpenedByName,
                "server",
                session.ServerId.ToString(),
                JsonSerializer.Serialize(new { session.Id, result.Bytes, result.Sha256, error }),
                null,
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "更新终端会话 {SessionId} 收尾状态失败。", session.Id);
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
