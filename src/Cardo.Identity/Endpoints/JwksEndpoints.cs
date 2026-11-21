using System.Text.Json;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

public static class JwksEndpoints
{
    public static void MapJwksEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/connect/jwks", GetAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>();
    }

    private static async Task<IResult> GetAsync(
        SigningKeyService signingKeys,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "public, max-age=300";
        await signingKeys.GetActiveAsync(cancellationToken);
        var jwks = await signingKeys.GetPublicJwksAsync(cancellationToken);
        var keys = jwks.Select(json => JsonSerializer.Deserialize<JsonElement>(json)).ToList();
        return Results.Json(new { keys });
    }
}
