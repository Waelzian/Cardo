using System.Net.Sockets;

namespace Cardo.Platform.Health;

/// <summary>轻量依赖连通性探测：只建立 TCP 连接，不发送认证或业务数据。</summary>
public static class TcpDependencyProbe
{
    public static async Task<bool> CanConnectAsync(
        string host,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, linked.Token);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException
                                   || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
