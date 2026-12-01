using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Google.Protobuf;

namespace Cardo.ServerControl.Services;

/// <summary>终端 WebSocket 与代理消息之间的编码：文本控制帧、二进制输入与关闭帧。</summary>
internal static class TerminalSocketProtocol
{
    public static async Task<bool> HandleTextAsync(
        ServerAgentSessionHub hub,
        Guid serverId,
        string key,
        byte[] data)
    {
        var text = Encoding.UTF8.GetString(data);

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String)
            {
                switch (type.GetString())
                {
                    case "resize":
                        hub.Send(serverId, new ServerMessage
                        {
                            TerminalResize = new TerminalResize
                            {
                                SessionId = key,
                                Cols = Clamp(root, "cols", 20, 500, 120),
                                Rows = Clamp(root, "rows", 5, 200, 32),
                            },
                        });
                        return false;

                    case "input":
                        if (root.TryGetProperty("data", out var value)
                            && value.ValueKind == JsonValueKind.String)
                        {
                            var input = Encoding.UTF8.GetBytes(value.GetString() ?? string.Empty);
                            hub.Send(serverId, InputMessage(key, input));
                        }

                        return false;

                    case "close":
                        return true;
                }
            }
        }
        catch (JsonException)
        {
            // 普通文本按键盘输入处理。
        }

        hub.Send(serverId, InputMessage(key, data));
        return false;
    }

    public static ServerMessage InputMessage(string key, byte[] data)
        => new()
        {
            TerminalInput = new TerminalInput
            {
                SessionId = key,
                Data = ByteString.CopyFrom(data),
            },
        };

    public static async Task<(WebSocketMessageType Type, byte[] Data)?> ReceiveAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        using var accumulator = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            accumulator.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return (result.MessageType, accumulator.ToArray());
            }

            if (accumulator.Length > 1024 * 1024)
            {
                throw new WebSocketException("终端输入单帧超过 1 MiB。");
            }
        }
    }

    public static async Task SendCloseAsync(
        WebSocket socket,
        TerminalClosed closed,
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

        await socket.SendAsync(
            Encoding.UTF8.GetBytes(payload),
            WebSocketMessageType.Text,
            true,
            cancellationToken);
    }

    private static int Clamp(JsonElement root, string name, int min, int max, int fallback)
        => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number)
            ? Math.Clamp(number, min, max)
            : fallback;
}
