using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Background;

/// <summary>实例健康聚合：部署健康取启用实例的最差状态。</summary>
internal static class InstanceHealthAggregator
{
    public static string Aggregate(IReadOnlyList<InstanceProbeResult> results)
    {
        if (results.Count == 0)
        {
            return DeploymentHealthStatuses.Unknown;
        }

        if (results.Any(x => x.Status == DeploymentHealthStatuses.Unreachable))
        {
            return DeploymentHealthStatuses.Unreachable;
        }

        if (results.Any(x => x.Status == DeploymentHealthStatuses.Unauthorized))
        {
            return DeploymentHealthStatuses.Unauthorized;
        }

        if (results.Any(x => x.Status == DeploymentHealthStatuses.Degraded))
        {
            return DeploymentHealthStatuses.Degraded;
        }

        return results.All(x => x.Status == DeploymentHealthStatuses.Healthy)
            ? DeploymentHealthStatuses.Healthy
            : DeploymentHealthStatuses.Unknown;
    }
}

internal sealed record InstanceProbeResult(
    Guid InstanceId,
    string Status,
    string? Error,
    string? ReasonCode,
    string? Version,
    int? LatencyMs = null);
