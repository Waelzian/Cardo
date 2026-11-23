namespace Cardo.Shared;

/// <summary>全局概览中的网关摘要。由 GatewayControl 提供，ControlPanel 只做聚合。</summary>
public sealed record GatewayDeploymentOverview(
    Guid Id,
    string Name,
    string EnvironmentName,
    string HealthStatus,
    string? AppliedReleaseStatus,
    long? AppliedVersion,
    bool DriftOpen);

public sealed record GatewayOverview(
    int Environments,
    int Deployments,
    int Healthy,
    int Unreachable,
    int PendingDrift,
    int CertificatesExpiring,
    int CertificatesExpired,
    IReadOnlyList<GatewayDeploymentOverview> Items);

public interface IGatewayOverviewProvider
{
    Task<GatewayOverview> GetAsync(CancellationToken cancellationToken);
}
