using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ChangesetEndpoints
{
    public static void MapChangesetEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/changeset", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        ChangesetService changeset,
        CancellationToken cancellationToken)
        => Results.Ok(await changeset.GetAsync(deploymentId, cancellationToken));
}
