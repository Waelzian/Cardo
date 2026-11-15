using Mc609.IdP.Services;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.IdP.Endpoints;

public static class TokenEndpoint
{
    public static void MapTokenEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/token", HandleAsync)
            .RequireCors(Mc609Defaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.Token);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        TokenEndpointService service,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";
        httpContext.Response.Headers.Pragma = "no-cache";

        var result = await service.HandleAsync(httpContext.Request, cancellationToken);

        if (result.Response is not null)
        {
            return Results.Json(result.Response);
        }

        if (result.StatusCode == StatusCodes.Status401Unauthorized)
        {
            httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"mc609\"";
        }

        var payload = new Dictionary<string, string?>
        {
            ["error"] = result.Error,
            ["error_description"] = result.ErrorDescription,
        };

        return Results.Json(payload, statusCode: result.StatusCode);
    }
}
