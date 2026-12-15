using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Services;

public static class GatewayInstanceMapper
{
    public static GatewayInstanceResponse ToResponse(GatewayInstance instance)
        => new(
            instance.Id,
            instance.DeploymentId,
            instance.Name,
            instance.Role,
            instance.Enabled,
            instance.AgentMode,
            instance.Agent?.Id,
            instance.HostNodeId,
            instance.RuntimeProvider,
            instance.RuntimeResourceRef,
            instance.RuntimeConfigHash,
            instance.RuntimeValidationError,
            instance.StreamPortRangeSource,
            instance.RuntimeLimits,
            instance.ObservedPortMappings,
            instance.StreamPortRangeStart,
            instance.StreamPortRangeEnd,
            instance.ApisixVersion,
            instance.LastHealthStatus,
            instance.LastHealthError,
            instance.LastHealthAt,
            instance.ObservedAt,
            instance.Endpoints
                .Where(x => x.DeletedAt == null)
                .OrderBy(x => x.Role)
                .ThenBy(x => x.Port)
                .Select(x => new GatewayEndpointResponse(
                    x.Id,
                    x.Role,
                    x.Scheme,
                    x.Host,
                    x.Port,
                    x.Path,
                    x.Scope,
                    x.Source,
                    x.TlsVerify,
                    x.Enabled))
                .ToList());
}
