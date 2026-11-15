using System.Text.Json;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class PasskeyEndpoints
{
    public static void MapPasskeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/passkey");

        group.MapPost("/begin", BeginLoginAsync)
            .RequireRateLimiting(RateLimitPolicies.Login);
        group.MapPost("/complete", CompleteLoginAsync)
            .RequireRateLimiting(RateLimitPolicies.Login);
    }

    private static async Task<IResult> BeginLoginAsync(
        PasskeyLoginBeginRequest request,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var options = await passkeys.BeginLoginAsync(request.UserName, cancellationToken);
        return Results.Ok(new PasskeyLoginBeginResponse(
            options.CeremonyId,
            ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompleteLoginAsync(
        PasskeyLoginCompleteRequest request,
        PasskeyService passkeys,
        UserViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await passkeys.CompleteLoginAsync(
            request.CeremonyId,
            request.Assertion,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await AuthEndpoints.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    internal static JsonElement ParseOptions(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
