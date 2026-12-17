using System.Net.Sockets;
using System.Text;

namespace Cardo.Platform.Health;

public enum RedisProbeResult
{
    Ok,
    Unavailable,
    AuthFailed,
}

/// <summary>Redis TCP + AUTH + PING 连通性检查，供 Host 与 IdP 就绪检查共用。</summary>
public static class RedisHealthProbe
{
    private const string CrLf = "\r\n";

    public static async Task<RedisProbeResult> ProbeAsync(
        string host,
        int port,
        string? password,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, cts.Token);
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
            using var writer = new StreamWriter(
                stream,
                new UTF8Encoding(false),
                1024,
                leaveOpen: true)
            {
                NewLine = CrLf,
                AutoFlush = true,
            };

            if (!string.IsNullOrEmpty(password))
            {
                await writer.WriteAsync(
                    $"*2{CrLf}$4{CrLf}AUTH{CrLf}${Encoding.UTF8.GetByteCount(password)}{CrLf}{password}{CrLf}");
                var auth = await reader.ReadLineAsync(cts.Token);
                if (auth is null)
                {
                    return RedisProbeResult.Unavailable;
                }

                if (!auth.StartsWith("+OK", StringComparison.Ordinal))
                {
                    return auth.StartsWith("-", StringComparison.Ordinal)
                        ? RedisProbeResult.AuthFailed
                        : RedisProbeResult.Unavailable;
                }
            }

            await writer.WriteAsync($"*1{CrLf}$4{CrLf}PING{CrLf}");
            var pong = await reader.ReadLineAsync(cts.Token);
            if (pong is null)
            {
                return RedisProbeResult.Unavailable;
            }

            if (string.Equals(pong, "+PONG", StringComparison.Ordinal))
            {
                return RedisProbeResult.Ok;
            }

            return pong.StartsWith("-NOAUTH", StringComparison.OrdinalIgnoreCase)
                ? RedisProbeResult.AuthFailed
                : RedisProbeResult.Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException
                                   || !cancellationToken.IsCancellationRequested)
        {
            return RedisProbeResult.Unavailable;
        }
    }
}
