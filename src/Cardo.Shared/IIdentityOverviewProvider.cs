namespace Cardo.Shared;

/// <summary>全局概览中的身份摘要。由 IdP 提供，Control Plane 通过内部 API 聚合。</summary>
public sealed record IdentityOverviewSummary(
    bool Available,
    int Users,
    int ActiveUsers,
    int Groups,
    int Clients,
    int Resources);

public interface IIdentityOverviewProvider
{
    Task<IdentityOverviewSummary> GetAsync(CancellationToken cancellationToken);
}
