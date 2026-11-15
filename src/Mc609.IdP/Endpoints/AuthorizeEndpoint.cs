using Mc609.IdP.Models;
using Mc609.IdP.Services;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.IdP.Endpoints;

public static class AuthorizeEndpoint
{
    public static void MapAuthorizeEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/connect/authorize", HandleAsync)
            .RequireCors(Mc609Defaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.Authorize);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        Guid? request_id,
        AuthorizeService service,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var outcome = request_id is { } id
            ? await service.ContinueAsync(id, httpContext, cancellationToken)
            : await service.StartAsync(httpContext.Request.Query, httpContext, cancellationToken);

        if (outcome.IsRedirect)
        {
            return Results.Redirect(outcome.RedirectUrl!);
        }

        await OidcHtmlError.WriteAsync(
            httpContext,
            outcome.ErrorTitle ?? "授权请求无效",
            outcome.ErrorMessage ?? "授权请求参数不正确。");

        return Results.Empty;
    }
}
