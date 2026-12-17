using Cardo.GatewayControl.Apisix;
using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>网关令牌映射 Redis 连通性与认证检查；不可达或认证失败降级但不阻止控制面就绪。</summary>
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

        var host = string.IsNullOrWhiteSpace(redis.HealthHost) ? redis.Host : redis.HealthHost;
        var result = await RedisHealthProbe.ProbeAsync(
            host,
            redis.Port,
            redis.Password,
            TimeSpan.FromSeconds(1),
            cancellationToken);

        if (result == RedisProbeResult.Ok)
        {
            return HealthCheckResult.Healthy("网关 Redis 连接正常。");
        }

        if (result == RedisProbeResult.AuthFailed)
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
}
