using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAppRegistryWriter
{
    /// <summary>
    /// 应用商店网关固定对应一个 default 实例；登记时同步运行时、端口段与 admin/metrics/data 端点。
    /// 应用重新运行时恢复 Enabled；Agent 绑定关系保持不变。
    /// </summary>
    private async Task<bool> EnsureAppStoreInstanceAsync(
        GatewayDeployment deployment,
        GatewayAppTarget target,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
            .Include(x => x.Endpoints)
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deployment.Id
                     && x.DeletedAt == null
                     && (x.Name == "default" || x.Role == GatewayInstanceRoles.Primary),
                cancellationToken);

        var hasBoundAgent = instance is not null
                            && await db.GatewayAgents.AnyAsync(
                                x => x.InstanceId == instance.Id
                                     && x.Status != GatewayAgentStatuses.Revoked,
                                cancellationToken);

        var changed = false;

        if (instance is null)
        {
            instance = new GatewayInstance
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                Name = "default",
                Role = GatewayInstanceRoles.Primary,
                Enabled = true,
                AgentMode = target.AgentMode,
                HostNodeId = deployment.HostNodeId,
                RuntimeProvider = target.RuntimeKind,
                RuntimeResourceRef = target.RuntimeResourceRef,
                StreamPortRangeStart = target.StreamPortRangeStart,
                StreamPortRangeEnd = target.StreamPortRangeEnd,
                StreamPortRangeSource = target.StreamPortRangeStart is null ? null : "observed",
                ObservedPortMappings = "[]",
                RuntimeLimits = "{}",
                LastHealthStatus = DeploymentHealthStatuses.Unknown,
                CreatedAt = now,
                UpdatedAt = now,
            };

            db.GatewayInstances.Add(instance);
            changed = true;
        }
        else
        {
            if (instance.HostNodeId != deployment.HostNodeId)
            {
                instance.HostNodeId = deployment.HostNodeId;
                changed = true;
            }

            if (!instance.Enabled)
            {
                instance.Enabled = true;
                changed = true;
            }

            if (instance.RuntimeProvider != target.RuntimeKind)
            {
                instance.RuntimeProvider = target.RuntimeKind;
                changed = true;
            }

            if (instance.RuntimeResourceRef != target.RuntimeResourceRef)
            {
                instance.RuntimeResourceRef = target.RuntimeResourceRef;
                changed = true;
            }

            var desiredMode = hasBoundAgent ? GatewayAgentModes.External : target.AgentMode;
            if (instance.AgentMode != desiredMode)
            {
                instance.AgentMode = desiredMode;
                changed = true;
            }

            if (target.StreamPortRangeStart is not null
                && instance.StreamPortRangeSource != "declared"
                && (instance.StreamPortRangeStart != target.StreamPortRangeStart
                    || instance.StreamPortRangeEnd != target.StreamPortRangeEnd))
            {
                instance.StreamPortRangeStart = target.StreamPortRangeStart;
                instance.StreamPortRangeEnd = target.StreamPortRangeEnd;
                instance.StreamPortRangeSource = "observed";
                changed = true;
            }

            if (changed)
            {
                instance.UpdatedAt = now;
            }
        }

        if (SyncEndpoint(
                instance,
                GatewayEndpointRoles.Admin,
                target.AdminUrl,
                GatewayEndpointScopes.Internal,
                now))
        {
            changed = true;
        }

        if (SyncEndpoint(
                instance,
                GatewayEndpointRoles.Metrics,
                target.MetricsUrl,
                GatewayEndpointScopes.Internal,
                now))
        {
            changed = true;
        }
        else if (string.IsNullOrWhiteSpace(target.MetricsUrl)
                 && DisableEndpoint(instance, GatewayEndpointRoles.Metrics, now))
        {
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(target.DataPlaneUrl)
            && Uri.TryCreate(target.DataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            var dataRole = dataUri.Scheme == Uri.UriSchemeHttps
                ? GatewayEndpointRoles.Https
                : GatewayEndpointRoles.Http;

            if (SyncEndpoint(
                    instance,
                    dataRole,
                    target.DataPlaneUrl,
                    GatewayEndpointScopes.Public,
                    now))
            {
                changed = true;
            }
        }

        return changed;
    }

    private static bool DisableEndpoint(
        GatewayInstance instance,
        string role,
        DateTimeOffset now)
    {
        var existing = instance.Endpoints.FirstOrDefault(
            x => x.DeletedAt == null && x.Role == role);

        if (existing is null || !existing.Enabled)
        {
            return false;
        }

        existing.Enabled = false;
        existing.UpdatedAt = now;
        return true;
    }

    private static bool SyncEndpoint(
        GatewayInstance instance,
        string role,
        string? url,
        string scope,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        var path = uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath;
        var isDataEndpoint = role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https;

        var existing = instance.Endpoints.FirstOrDefault(x =>
            x.DeletedAt == null
            && (isDataEndpoint
                ? x.Role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https
                : x.Role == role));

        if (existing is null)
        {
            instance.Endpoints.Add(new GatewayEndpoint
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = instance.DeploymentId,
                InstanceId = instance.Id,
                Role = role,
                Scheme = scheme,
                Host = uri.Host,
                Port = uri.Port,
                Path = path,
                Scope = scope,
                Source = GatewayEndpointSources.Declared,
                TlsVerify = true,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });

            return true;
        }

        if (existing.Role == role
            && existing.Scheme == scheme
            && existing.Host == uri.Host
            && existing.Port == uri.Port
            && existing.Path == path)
        {
            return false;
        }

        existing.Role = role;
        existing.Scheme = scheme;
        existing.Host = uri.Host;
        existing.Port = uri.Port;
        existing.Path = path;
        existing.Scope = scope;
        existing.UpdatedAt = now;
        return true;
    }
}
