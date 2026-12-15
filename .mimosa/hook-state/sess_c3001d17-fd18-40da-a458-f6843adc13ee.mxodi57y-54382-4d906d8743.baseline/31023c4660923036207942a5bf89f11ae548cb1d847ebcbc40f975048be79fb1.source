using Cardo.Platform.Health;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>启动配置自检：令牌一致性与关键密钥缺失在就绪端点中明确点名配置键。</summary>
public sealed class ConfigurationHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var internalToken = configuration["Idp:InternalApiToken"]?.Trim() ?? string.Empty;
        var serviceToken = configuration["Gateway:CardoAuth:ServiceToken"]?.Trim() ?? string.Empty;
        var panelSecret = configuration["Panel:Oidc:ClientSecret"] ?? string.Empty;

        if (internalToken.Length == 0)
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                "缺少配置 Idp:InternalApiToken。",
                "config_missing",
                "通过环境变量 Idp__InternalApiToken 注入身份服务内部令牌，并与 Gateway:CardoAuth:ServiceToken 保持一致。"));
        }

        if (serviceToken.Length == 0)
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                "缺少配置 Gateway:CardoAuth:ServiceToken。",
                "config_missing",
                "通过环境变量 Gateway__CardoAuth__ServiceToken 注入网关服务令牌，并与 Idp:InternalApiToken 保持一致。"));
        }

        if (!string.Equals(internalToken, serviceToken, StringComparison.Ordinal))
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                "配置不一致：Idp:InternalApiToken 与 Gateway:CardoAuth:ServiceToken 必须相同。",
                "config_token_mismatch",
                "检查这两项配置并由同一份密钥源注入；修改后重启控制面。"));
        }

        if (panelSecret.Length < 16)
        {
            return Task.FromResult(HealthCheckData.Unhealthy(
                "配置 Panel:Oidc:ClientSecret 未配置或少于 16 个字符。",
                "config_missing",
                "配置面板 OIDC 客户端密钥；启动后由控制面同步到 IdP。"));
        }

        return Task.FromResult(HealthCheckResult.Healthy("关键配置自检通过。"));
    }
}
