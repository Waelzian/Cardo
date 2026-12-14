using Cardo.Identity.Models;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

public static class DeviceAuthorizationEndpoint
{
    public static void MapDeviceAuthorizationEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/device_authorization", HandleAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.DeviceAuthorization);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        ClientAuthenticator authenticator,
        DeviceAuthorizationService service,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        if (httpContext.Request.ContentLength is > 16 * 1024)
        {
            return Error("invalid_request", "请求体过大。");
        }

        if (!httpContext.Request.HasFormContentType)
        {
            return Error("invalid_request", "必须使用 application/x-www-form-urlencoded。");
        }

        var form = await httpContext.Request.ReadFormAsync(cancellationToken);
        var auth = await authenticator.AuthenticateAsync(httpContext.Request, form, cancellationToken);

        if (auth.Client is null)
        {
            if (auth.IsClientAuthenticationFailure)
            {
                httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"cardo\"";
                return Error(auth.Error ?? "invalid_client", auth.ErrorDescription, 401);
            }

            return Error(auth.Error ?? "invalid_request", auth.ErrorDescription);
        }

        try
        {
            var response = await service.AuthorizeAsync(auth.Client, form, cancellationToken);
            return Results.Json(response);
        }
        catch (OidcTokenException ex)
        {
            return Error(ex.Error, ex.Message);
        }
    }

    private static IResult Error(string error, string? description, int statusCode = 400)
        => Results.Json(
            new Dictionary<string, string?>
            {
                ["error"] = error,
                ["error_description"] = description,
            },
            statusCode: statusCode);
}
