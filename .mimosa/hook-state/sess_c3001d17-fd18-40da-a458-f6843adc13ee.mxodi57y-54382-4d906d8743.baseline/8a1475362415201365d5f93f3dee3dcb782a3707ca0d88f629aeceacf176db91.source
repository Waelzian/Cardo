using Cardo.GatewayControl.Apisix;
using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>网关令牌映射 Redis 连通性；不可达降级但不阻止控制面就绪。</summary>
public sealed class RedisReadinessHealthCheck(
    IOptions<CardoAuthOptions> cardoAuth) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var redis = cardoAuth.Value.Redis;
        if (string.IsNullOrWhiteSpace(redis.Host))
        {
            return HealthCheckResult.Healthy("未配置网关 Redis。");
        }

        var connected = await TcpDependencyProbe.CanConnectAsync(
            redis.Host,
            redis.Port,
            TimeSpan.FromSeconds(1),
            cancellationToken);

        return connected
            ? HealthCheckResult.Healthy("网关 Redis 连接正常。")
            : HealthCheckData.Degraded(
                "网关 Redis 不可达。",
                "redis_unavailable",
                "确认 Redis 服务运行并检查 Gateway:CardoAuth:Redis 的 Host/Port 配置。");
    }
}
