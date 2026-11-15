using System.Text.Json;
using Mc609.IdP.Services;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.IdP.Endpoints;

public static class JwksEndpoints
{
    public static void MapJwksEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/connect/jwks", GetAsync)
            .RequireCors(Mc609Defaults.OidcCorsPolicy)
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
