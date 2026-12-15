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
}
