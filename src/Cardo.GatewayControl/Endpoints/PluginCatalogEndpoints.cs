using Cardo.GatewayControl.Compilation;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginCatalogEndpoints
{
    public static void MapPluginCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/plugin-catalog", Get)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static IResult Get() => Results.Ok(PluginCatalog.ToResponse());
}
