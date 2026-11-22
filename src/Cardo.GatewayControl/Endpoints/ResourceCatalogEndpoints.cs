using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ResourceCatalogEndpoints
{
    public static void MapResourceCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/resources", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static async Task<IResult> ListAsync(
        IResourceCatalog catalog,
        CancellationToken cancellationToken)
    {
        var resources = await catalog.ListAsync(cancellationToken);

        return Results.Ok(resources.Select(x => new Contracts.GatewayResourceOption(
            x.Identifier,
            x.DisplayName,
            x.Enabled,
            x.Scopes)).ToList());
    }
}
