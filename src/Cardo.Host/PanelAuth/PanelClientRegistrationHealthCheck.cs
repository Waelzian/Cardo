using Cardo.Platform.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Host.PanelAuth;

/// <summary>面板 OIDC 客户端同步未完成时，就绪检查失败并给出可操作原因。</summary>
public sealed class PanelClientRegistrationHealthCheck(PanelClientRegistrationState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var snapshot = state.Current;

        return Task.FromResult(snapshot.Healthy
            ? HealthCheckResult.Healthy(snapshot.Message)
            : HealthCheckData.Unhealthy(
                snapshot.Message,
                "panel_client_not_registered",
                "检查 IdP 是否可达，以及 Panel:Oidc:ClientSecret 与 Idp:InternalApiToken 是否一致。"));
    }
}
