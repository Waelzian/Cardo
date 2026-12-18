using System.Net.Sockets;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

public sealed partial class DeploymentHealthService
{
    private async Task MarkUnknownAsync(
        CardoDbContext db,
        GatewayDeployment deployment,
        string error)
    {
        using var recovery = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await MarkAllAsync(
                db,
                deployment,
                DeploymentHealthStatuses.Unknown,
                error,
                recovery.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "记录部署 {DeploymentId} 探测失败状态失败。", deployment.Id);
        }
    }

    private async Task<string?> ProbeDataPlaneAsync(
        GatewayInstance instance,
        Guid? onlineAgentId,
        CancellationToken cancellationToken)
    {
        foreach (var endpoint in instance.Endpoints.Where(x =>
                     x.Enabled && x.Role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https))
        {
            var host = endpoint.Host;
            if (host is "0.0.0.0" or "::" or "*")
            {
                host = "127.0.0.1";
            }

            if (onlineAgentId is { } agentId && !string.Equals(host, "127.0.0.1", StringComparison.Ordinal))
            {
                var probe = await relay.ProbeNetworkAsync(agentId, host, endpoint.Port, 2000, cancellationToken);
                if (!probe.Reachable)
                {
                    return $"data_plane_unreachable:{endpoint.Host}:{endpoint.Port}";
                }
                continue;
            }

            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                await client.ConnectAsync(host, endpoint.Port, timeout.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException
                                       || !cancellationToken.IsCancellationRequested)
            {
                return $"data_plane_unreachable:{endpoint.Host}:{endpoint.Port}";
            }
        }

        return null;
    }

    private async Task ProbeLegacyDeploymentAsync(
        CardoDbContext db,
        IGatewayDataPlane apisix,
        GatewayDeployment deployment,
        DeploymentKeys keys,
        CancellationToken cancellationToken)
    {
        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Viewer, cancellationToken);
        var status = probe.Reachable
            ? DeploymentHealthStatuses.Healthy
            : probe.ErrorKind == ApisixProbeErrorKind.Unauthorized
                ? DeploymentHealthStatuses.Unauthorized
                : DeploymentHealthStatuses.Unreachable;

        await UpdateDeploymentHealthAsync(
            db,
            deployment.Id,
            status,
            (int)Math.Min(probe.LatencyMs, int.MaxValue),
            probe.Reachable ? null : probe.Error,
            string.IsNullOrWhiteSpace(probe.Version) ? deployment.ApisixVersion : probe.Version,
            cancellationToken);
    }

    private async Task MarkAllAsync(
        CardoDbContext db,
        GatewayDeployment deployment,
        string status,
        string error,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        await db.GatewayInstances
            .Where(x => x.DeploymentId == deployment.Id
                        && x.DeletedAt == null
                        && x.Enabled)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthError, error)
                    .SetProperty(x => x.LastHealthAt, now),
                cancellationToken);

        await UpdateDeploymentHealthAsync(
            db,
            deployment.Id,
            status,
            null,
            error,
            deployment.ApisixVersion,
            cancellationToken);
    }

    private async Task UpdateInstanceHealthAsync(
        CardoDbContext db,
        InstanceProbeResult result,
        CancellationToken cancellationToken)
        => await db.GatewayInstances
            .Where(x => x.Id == result.InstanceId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, result.Status)
                    .SetProperty(x => x.LastHealthLatencyMs, result.LatencyMs)
                    .SetProperty(x => x.LastHealthError, result.Error)
                    .SetProperty(x => x.LastHealthAt, clock.UtcNow)
                    .SetProperty(x => x.ApisixVersion, result.Version),
                cancellationToken);

    private async Task UpdateDeploymentHealthAsync(
        CardoDbContext db,
        Guid deploymentId,
        string status,
        int? latencyMs,
        string? error,
        string? version,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthLatencyMs, latencyMs)
                    .SetProperty(x => x.LastHealthError, error)
                    .SetProperty(x => x.LastHealthAt, now)
                    .SetProperty(
                        x => x.LastHealthChangedAt,
                        x => x.LastHealthStatus == status ? (x.LastHealthChangedAt ?? now) : now)
                    .SetProperty(x => x.ApisixVersion, version),
                cancellationToken);
    }
}
