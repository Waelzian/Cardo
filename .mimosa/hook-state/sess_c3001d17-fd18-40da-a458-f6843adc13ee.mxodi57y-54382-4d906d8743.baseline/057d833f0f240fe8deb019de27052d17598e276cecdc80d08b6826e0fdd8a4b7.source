using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

public static class DiscoveryEndpoints
{
    public static void MapDiscoveryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/openid-configuration", GetAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>();

        app.MapGet("/.well-known/oauth-authorization-server", GetAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>();
    }

    private static async Task<IResult> GetAsync(
        OidcMetadataService metadata,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "public, max-age=60";
        return Results.Json(await metadata.BuildAsync(cancellationToken));
    }
}
