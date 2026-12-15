using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentService
{
    private static string NormalizeIdentityMode(string? value)
    {
        var mode = string.IsNullOrWhiteSpace(value)
            ? GatewayIdentityModes.Cardo
            : value.Trim().ToLowerInvariant();

        if (!GatewayIdentityModes.IsValid(mode))
        {
            throw BusinessErrorException.Invalid(
                "invalid_identity_mode",
                "身份模式只能是 cardo、native 或 hybrid。");
        }

        return mode;
    }

    private static void ValidateInitialInstance(
        DeploymentInitialInstanceInput input,
        string adminUrl,
        string? dataPlaneUrl,
        DateTimeOffset now)
        => _ = CreateInitialInstance(Guid.Empty, null, input, adminUrl, dataPlaneUrl, now);

    private static GatewayInstance CreateInitialInstance(
        Guid deploymentId,
        Guid? hostNodeId,
        DeploymentInitialInstanceInput input,
        string adminUrl,
        string? dataPlaneUrl,
        DateTimeOffset now)
    {
        var instance = new GatewayInstance
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Name = GatewayInstanceRules.RequireName(input.Name ?? "default"),
            Role = GatewayInstanceRoles.Primary,
            Enabled = true,
            AgentMode = GatewayInstanceRules.RequireAgentMode(input.AgentMode),
            HostNodeId = hostNodeId,
            RuntimeProvider = GatewayInstanceRules.Trim(input.RuntimeProvider, 50),
            RuntimeResourceRef = GatewayInstanceRules.Trim(input.RuntimeResourceRef, 200),
            StreamPortRangeStart = input.StreamPortRangeStart,
            StreamPortRangeEnd = input.StreamPortRangeEnd,
            StreamPortRangeSource = input.StreamPortRangeStart is null ? null : "declared",
            ObservedPortMappings = "[]",
            RuntimeLimits = "{}",
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            CreatedAt = now,
            UpdatedAt = now,
        };

        GatewayInstanceRules.ValidatePortRange(input.StreamPortRangeStart, input.StreamPortRangeEnd);

        if (input.Endpoints is { Count: > 0 })
        {
            var endpoints = GatewayEndpointSync.Normalize(input.Endpoints);
            if (!endpoints.Any(x => x.Role == GatewayEndpointRoles.Admin && (x.Enabled ?? true)))
            {
                throw BusinessErrorException.Invalid(
                    "instance_admin_endpoint_required",
                    "启用的初始实例必须至少包含一个 admin 端点。");
            }

            GatewayEndpointSync.Add(instance, endpoints, now);
            return instance;
        }

        SyncEndpoint(instance, GatewayEndpointRoles.Admin, adminUrl, GatewayEndpointScopes.Internal, now);
        if (!string.IsNullOrWhiteSpace(dataPlaneUrl))
        {
            SyncEndpoint(
                instance,
                dataPlaneUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    ? GatewayEndpointRoles.Https
                    : GatewayEndpointRoles.Http,
                dataPlaneUrl,
                GatewayEndpointScopes.Public,
                now);
        }

        return instance;
    }
}
