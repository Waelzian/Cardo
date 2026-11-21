using Cardo.GatewayControl.Apisix;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class GatewayProbeEndpoints
{
    public static void MapGatewayProbeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/control/gateway/probe", ProbeAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static async Task<IResult> ProbeAsync(
        ApisixAdminClient client,
        CancellationToken cancellationToken)
        => Results.Ok(await client.ProbeAsync(cancellationToken));
}
