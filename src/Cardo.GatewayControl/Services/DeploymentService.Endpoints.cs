using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentService
{
    private async Task SyncDeploymentEndpointsAsync(
        GatewayDeployment deployment,
        string adminUrl,
        string? dataPlaneUrl,
        CancellationToken cancellationToken)
    {
        var instances = await db.GatewayInstances
            .Include(x => x.Endpoints)
            .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
            .OrderByDescending(x => x.Role == GatewayInstanceRoles.Primary)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        if (instances.Count > 1)
        {
            throw BusinessErrorException.Conflict(
                "gateway_endpoints_managed_per_instance",
                "该部署有多个实例，Admin/业务地址必须按实例维护，不能直接改部署级地址。");
        }

        var now = clock.UtcNow;

        if (instances.Count == 0)
        {
            deployment.Instances.Add(CreateDefaultInstance(
                deployment.Id,
                deployment.HostNodeId,
                adminUrl,
                dataPlaneUrl,
                now));
            return;
        }

        var instance = instances[0];
        SyncEndpoint(instance, GatewayEndpointRoles.Admin, adminUrl, GatewayEndpointScopes.Internal, now);

        if (!string.IsNullOrWhiteSpace(dataPlaneUrl)
            && Uri.TryCreate(dataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            SyncEndpoint(
                instance,
                dataUri.Scheme == Uri.UriSchemeHttps
                    ? GatewayEndpointRoles.Https
                    : GatewayEndpointRoles.Http,
                dataPlaneUrl,
                GatewayEndpointScopes.Public,
                now);
        }
        else
        {
            foreach (var stale in instance.Endpoints.Where(x =>
                         x.DeletedAt == null
                         && x.Source == GatewayEndpointSources.Declared
                         && x.Role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https))
            {
                stale.DeletedAt = now;
                stale.UpdatedAt = now;
            }
        }

        instance.UpdatedAt = now;
    }

    private static GatewayInstance CreateDefaultInstance(
        Guid deploymentId,
        Guid? hostNodeId,
        string adminUrl,
        string? dataPlaneUrl,
        DateTimeOffset now)
    {
        var instance = new GatewayInstance
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Name = "default",
            Role = GatewayInstanceRoles.Primary,
            Enabled = true,
            AgentMode = GatewayAgentModes.None,
            HostNodeId = hostNodeId,
            ObservedPortMappings = "[]",
            RuntimeLimits = "{}",
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            CreatedAt = now,
            UpdatedAt = now,
        };

        SyncEndpoint(instance, GatewayEndpointRoles.Admin, adminUrl, GatewayEndpointScopes.Internal, now);

        if (!string.IsNullOrWhiteSpace(dataPlaneUrl)
            && Uri.TryCreate(dataPlaneUrl, UriKind.Absolute, out var dataUri))
        {
            SyncEndpoint(
                instance,
                dataUri.Scheme == Uri.UriSchemeHttps
                    ? GatewayEndpointRoles.Https
                    : GatewayEndpointRoles.Http,
                dataPlaneUrl,
                GatewayEndpointScopes.Public,
                now);
        }

        return instance;
    }

    private static void SyncEndpoint(
        GatewayInstance instance,
        string role,
        string? url,
        string scope,
        DateTimeOffset now)
    {
        if (!TryParseHttpEndpoint(url, out var endpoint))
        {
            return;
        }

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
                Scheme = endpoint.Scheme,
                Host = endpoint.Host,
                Port = endpoint.Port,
                Path = endpoint.Path,
                Scope = scope,
                Source = GatewayEndpointSources.Declared,
                TlsVerify = true,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });

            return;
        }

        existing.Role = role;
        existing.Scheme = endpoint.Scheme;
        existing.Host = endpoint.Host;
        existing.Port = endpoint.Port;
        existing.Path = endpoint.Path;
        existing.Scope = scope;
        existing.UpdatedAt = now;
    }

    private static bool TryParseHttpEndpoint(string? url, out ParsedEndpoint endpoint)
    {
        endpoint = default;

        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        endpoint = new ParsedEndpoint(
            uri.Scheme.ToLowerInvariant(),
            uri.Host,
            uri.Port,
            uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath);

        return true;
    }

    private readonly record struct ParsedEndpoint(
        string Scheme,
        string Host,
        int Port,
        string Path);
}
