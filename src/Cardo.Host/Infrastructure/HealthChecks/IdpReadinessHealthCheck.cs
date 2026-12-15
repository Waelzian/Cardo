using Cardo.Host.PanelAuth;
using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>控制面就绪依赖 IdP：读取 IdP /health/ready，避免只探测端口假健康。</summary>
public sealed class IdpReadinessHealthCheck(
    IdpProxyClient idp,
    ILogger<IdpReadinessHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                "/health/ready",
                content: null,
                source: null,
                timeout.Token);

            if (response.IsSuccessStatusCode)
            {
                return HealthCheckResult.Healthy("身份服务已就绪。");
            }

            logger.LogWarning("IdP 就绪检查返回 {Status}。", (int)response.StatusCode);
            return HealthCheckData.Unhealthy(
                $"身份服务未就绪（HTTP {(int)response.StatusCode}）。",
                "idp_not_ready",
                "检查 IdP 日志与它依赖的数据库/Redis；确认 Idp:Issuer 与 Idp:InternalUrl 可达。");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckData.Unhealthy(
                "身份服务就绪检查超时。",
                "idp_unavailable",
                "确认 IdP 进程正在运行，并检查 Idp:InternalUrl 与网络连通性。");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "IdP 就绪检查失败。");
            return HealthCheckData.Unhealthy(
                "身份服务不可达。",
                "idp_unavailable",
                "确认 IdP 进程正在运行，并检查 Idp:InternalUrl 与网络连通性。");
        }
    }
}
