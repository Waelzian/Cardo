using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;

namespace Cardo.ServerControl.Services;

internal delegate Task TerminalFrameSender(
    ReadOnlyMemory<byte> payload,
    WebSocketMessageType messageType,
    CancellationToken cancellationToken);

/// <summary>
/// 终端 WebSocket 与代理消息之间的编码约定：
/// 二进制帧首字节 <c>0x01</c> 表示 JSON 控制帧，<c>0x00</c> 表示终端输入；
/// 文本帧一律按终端输入处理，避免粘贴合法 JSON 被误当控制指令。
/// </summary>
internal static class TerminalSocketProtocol
{
    private const byte ControlFrame = 0x01;
    private const byte InputFrame = 0x00;
    private const int MaxFrameBytes = 1024 * 1024;

    public static async Task<bool> HandleTextAsync(
        ServerAgentSessionHub hub,
        Guid serverId,
        BulkStream stream,
        string key,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        await stream.SendDataAsync(data, cancellationToken);
        return false;
    }

    /// <summary>
    /// 控制帧 ping → 文本 pong 直接回给浏览器，用于 RTT 徽章；
    /// 不经过代理，避免把心跳写进终端会话。
    /// </summary>
    public static async Task<bool> TryPongAsync(
        WebSocket socket,
        ReadOnlyMemory<byte> data,
        TerminalFrameSender send,
        CancellationToken cancellationToken)
    {
        if (data.Length < 2 || data.Span[0] != ControlFrame)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(data.Span[1..]));
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String
                || type.GetString() != "ping")
            {
                return false;
            }

            var at = root.TryGetProperty("at", out var value) && value.TryGetInt64(out var number)
                ? number
                : 0;

            if (socket.State != WebSocketState.Open)
            {
                return true;
            }

            var payload = Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new { type = "pong", at }));

            await send(payload, WebSocketMessageType.Text, cancellationToken);

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static async Task<bool> HandleBinaryAsync(
        ServerAgentSessionHub hub,
        Guid serverId,
        BulkStream stream,
        string key,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        if (data.Length == 0)
        {
            return false;
        }

        var kind = data.Span[0];
        var payload = data[1..];

        if (kind == InputFrame)
        {
            await stream.SendDataAsync(payload, cancellationToken);
            return false;
        }

        if (kind != ControlFrame)
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(payload.Span);

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            switch (type.GetString())
            {
                case "resize":
                    await hub.SendAsync(serverId, new ServerMessage
                    {
                        TerminalResize = new TerminalResize
                        {
                            SessionId = key,
                            Cols = Clamp(root, "cols", 20, 500, 120),
                            Rows = Clamp(root, "rows", 5, 200, 32),
                        },
                    }, cancellationToken);
                    return false;

                case "input":
                    if (root.TryGetProperty("data", out var value)
                        && value.ValueKind == JsonValueKind.String)
                    {
                        var input = Encoding.UTF8.GetBytes(value.GetString() ?? string.Empty);
                        await stream.SendDataAsync(input, cancellationToken);
                    }

                    return false;

                case "close":
                    return true;
            }
        }
        catch (JsonException)
        {
            // 控制帧解析失败时不把内容当输入，避免误发。
        }

        return false;
    }

    public static async Task<ReceivedFrame?> ReceiveAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(8 * 1024);
        var length = 0;

        try
        {
            while (true)
            {
                if (length == buffer.Length)
                {
                    if (buffer.Length >= MaxFrameBytes)
                    {
                        throw new WebSocketException("终端输入单帧超过 1 MiB。");
                    }

                    var bigger = ArrayPool<byte>.Shared.Rent(Math.Min(buffer.Length * 2, MaxFrameBytes));
                    buffer.AsSpan(0, length).CopyTo(bigger);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = bigger;
                }

                var result = await socket.ReceiveAsync(buffer.AsMemory(length), cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    return null;
                }

                length += result.Count;

                if (result.EndOfMessage)
                {
                    return new ReceivedFrame(result.MessageType, buffer, length);
                }
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    public static async Task SendCloseAsync(
        WebSocket socket,
        TerminalClosed closed,
        TerminalFrameSender send,
        CancellationToken cancellationToken)
    {
        if (socket.State != WebSocketState.Open)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            type = "exit",
            exitCode = closed.ExitCode,
            reason = closed.Reason,
        });

        await send(
            Encoding.UTF8.GetBytes(payload),
            WebSocketMessageType.Text,
            cancellationToken);
    }

    private static int Clamp(JsonElement root, string name, int min, int max, int fallback)
        => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? Math.Clamp(number, min, max)
            : fallback;
}

/// <summary>从池化缓冲区借出的 WebSocket 帧；释放时归还缓冲。</summary>
internal sealed class ReceivedFrame(
    WebSocketMessageType type,
    byte[] buffer,
    int length) : IDisposable
{
    private int _disposed;

    public WebSocketMessageType Type { get; } = type;

    public ReadOnlyMemory<byte> Data => buffer.AsMemory(0, length);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
