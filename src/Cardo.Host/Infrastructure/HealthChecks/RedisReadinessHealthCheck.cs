using System.Net.Sockets;
using System.Text;
using Cardo.GatewayControl.Apisix;
using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>网关令牌映射 Redis 连通性与认证检查；不可达或认证失败降级但不阻止控制面就绪。</summary>
public sealed class RedisReadinessHealthCheck(
    IOptions<CardoAuthOptions> cardoAuth) : IHealthCheck
{
    private const string CrLf = "\r\n";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var redis = cardoAuth.Value.Redis;
        if (string.IsNullOrWhiteSpace(redis.Host))
        {
            return HealthCheckResult.Healthy("未配置网关 Redis。");
        }

        var host = string.IsNullOrWhiteSpace(redis.HealthHost) ? redis.Host : redis.HealthHost;
        var result = await ProbeAsync(host, redis.Port, redis.Password, cancellationToken);

        if (result == ProbeResult.Ok)
        {
            return HealthCheckResult.Healthy("网关 Redis 连接正常。");
        }

        if (result == ProbeResult.AuthFailed)
        {
            return HealthCheckData.Degraded(
                "网关 Redis 认证失败。",
                "redis_auth_failed",
                "检查 Gateway:CardoAuth:Redis:Password 与 Redis 的 requirepass 是否一致。");
        }

        return HealthCheckData.Degraded(
            "网关 Redis 不可达。",
            "redis_unavailable",
            "确认 Redis 服务运行并检查 Gateway:CardoAuth:Redis 的 Host/Port/HealthHost 配置。");
    }

    private static async Task<ProbeResult> ProbeAsync(
        string host,
        int port,
        string password,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token);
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
                var auth = await reader.ReadLineAsync(timeout.Token);
                if (auth is null)
                {
                    return ProbeResult.Unavailable;
                }

                if (!auth.StartsWith("+OK", StringComparison.Ordinal))
                {
                    return auth.StartsWith("-", StringComparison.Ordinal)
                        ? ProbeResult.AuthFailed
                        : ProbeResult.Unavailable;
                }
            }

            await writer.WriteAsync($"*1{CrLf}$4{CrLf}PING{CrLf}");
            var pong = await reader.ReadLineAsync(timeout.Token);
            if (pong is null)
            {
                return ProbeResult.Unavailable;
            }

            if (string.Equals(pong, "+PONG", StringComparison.Ordinal))
            {
                return ProbeResult.Ok;
            }

            return pong.StartsWith("-NOAUTH", StringComparison.OrdinalIgnoreCase)
                ? ProbeResult.AuthFailed
                : ProbeResult.Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException
                                   || !cancellationToken.IsCancellationRequested)
        {
            return ProbeResult.Unavailable;
        }
    }

    private enum ProbeResult
    {
        Ok,
        Unavailable,
        AuthFailed,
    }
}
