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
        // 仅用于本机/运维排查静态默认地址，只读；部署级探测走部署端点（写入健康与目录）。
        app.MapGet("/api/control/gateway/probe", ProbeAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));
    }

    private static async Task<IResult> ProbeAsync(
        IGatewayDataPlane plane,
        Microsoft.Extensions.Options.IOptionsMonitor<ApisixOptions> options,
        CancellationToken cancellationToken)
    {
        var access = options.CurrentValue;
        var connection = new ApisixConnection(access.AdminUrl, access.AdminKey, access.AdminKey);
        return Results.Ok(await plane.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken));
    }
}
