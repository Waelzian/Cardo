using System.Net.WebSockets;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using static Cardo.ServerControl.Services.TerminalSocketProtocol;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSocketBridge
{
    private async Task PumpAgentAsync(
        WebSocket socket,
        BulkStream stream,
        TerminalRecordingWriter recording,
        Guid sessionId,
        CancellationTokenSource idle,
        TimeSpan timeout,
        CancellationTokenSource linked,
        TerminalExitState exitState)
    {
        using var outputCts = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
        using var controlCts = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);

        var outputTask = PumpOutputAsync(
            socket,
            stream,
            recording,
            sessionId,
            idle,
            timeout,
            outputCts.Token);
        var controlTask = PumpControlAsync(
            socket,
            stream.ControlReader,
            exitState,
            controlCts.Token);

        var completed = await Task.WhenAny(outputTask, controlTask);
        Exception? failure;

        if (completed == outputTask)
        {
            failure = await ObserveAsync(outputTask);
            controlCts.Cancel();
            failure ??= await ObserveAsync(controlTask);
        }
        else
        {
            failure = await ObserveAsync(controlTask);

            // 给输出泵一个很短的排空窗口，尽量带走尾部字节或取到流错误，再取消并等待其结束。
            await Task.WhenAny(
                outputTask,
                Task.Delay(TimeSpan.FromMilliseconds(250), CancellationToken.None));
            outputCts.Cancel();
            failure ??= await ObserveAsync(outputTask);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private async Task PumpOutputAsync(
        WebSocket socket,
        BulkStream stream,
        TerminalRecordingWriter recording,
        Guid sessionId,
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
                    tracker.Touch(sessionId);

                    // 先保证浏览器实时输出，再尝试录制；录制失败绝不阻断实时流。
                    await SendFrameAsync(
                        socket,
                        chunk.Data,
                        WebSocketMessageType.Binary,
                        cancellationToken);

                    try
                    {
                        await recording.WriteOutputAsync(chunk.Data, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        // 录制写失败由关闭阶段的结果审计；实时输出继续。
                    }

                    break;

                case BulkEventKind.End:
                    return;

                case BulkEventKind.Error:
                    throw BulkErrorMapper.ToException(chunk.ErrorCode, chunk.ErrorMessage);
            }
        }
    }

    private async Task PumpControlAsync(
        WebSocket socket,
        ChannelReader<AgentMessage> control,
        TerminalExitState exitState,
        CancellationToken cancellationToken)
    {
        await foreach (var message in control.ReadAllAsync(cancellationToken))
        {
            if (message.PayloadCase == AgentMessage.PayloadOneofCase.TerminalClosed)
            {
                var closed = message.TerminalClosed;
                exitState.AgentClosed = true;
                exitState.ExitCode = closed.ExitCode;
                exitState.AgentReason = closed.Reason;

                try
                {
                    await SendCloseAsync(
                        socket,
                        closed,
                        (payload, type, ct) => SendFrameAsync(socket, payload, type, ct),
                        cancellationToken);
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException)
                {
                    // 浏览器已断开时仍以代理关闭原因收尾。
                }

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
                // 浏览器主动发送 Close 帧：视为客户端正常关闭，而不是异常断线。
                return true;
            }

            tracker.Touch(session.Id);

            var isText = frame.Type == WebSocketMessageType.Text;
            var isInput = frame.Data.Length > 0
                          && (isText || frame.Data.Span[0] == 0x00);
            if (isInput)
            {
                idle.CancelAfter(timeout);
            }

            var close = isText
                ? await HandleTextAsync(hub, session.ServerId, stream, key, frame.Data, cancellationToken)
                : await TryPongAsync(
                    socket,
                    frame.Data,
                    (payload, type, ct) => SendFrameAsync(socket, payload, type, ct),
                    cancellationToken)
                    ? false
                    : await HandleBinaryAsync(
                        hub,
                        session.ServerId,
                        stream,
                        key,
                        frame.Data,
                        cancellationToken);

            if (close)
            {
                return true;
            }
        }

        return socket.State == WebSocketState.CloseReceived;
    }
}
