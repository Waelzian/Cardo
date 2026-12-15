namespace Cardo.Shared.Abstractions;

/// <summary>全局概览中的服务器摘要。由 ServerControl 提供，ControlPanel 只做聚合。</summary>
public sealed record ServerOverviewSummary(
    int TotalServers,
    int OnlineServers,
    int OfflineServers,
    int PendingApprovals);

public interface IServerOverviewProvider
{
    Task<ServerOverviewSummary> GetAsync(CancellationToken cancellationToken);
}
