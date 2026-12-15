using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class CapabilityEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);

    public static void MapCapabilityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}");

        group.MapGet("/capabilities", GetAsync).RequireAuthorization(Read);
        group.MapGet("/upgrade-check", CheckAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        CapabilityProfileService capabilities,
        CancellationToken cancellationToken)
        => Results.Ok(await capabilities.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> CheckAsync(
        Guid deploymentId,
        CapabilityProfileService capabilities,
        CancellationToken cancellationToken)
        => Results.Ok(await capabilities.CheckAsync(deploymentId, cancellationToken));
}
