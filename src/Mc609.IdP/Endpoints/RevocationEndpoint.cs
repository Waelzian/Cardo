using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.IdP.Endpoints;

/// <summary>RFC 7009 撤回端点。未知令牌也返回 200，避免通过错误码探测令牌。</summary>
public static class RevocationEndpoint
{
    public static void MapRevocationEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/revocation", HandleAsync)
            .RequireCors(Mc609Defaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.Revocation);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        ClientAuthenticator authenticator,
        AccessTokenStore accessTokens,
        RefreshTokenStore refreshTokens,
        TokenRevocationStore revocations,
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
        var auth = await authenticator.AuthenticateAsync(
            httpContext.Request,
            form,
            cancellationToken);

        if (auth.Client is null)
        {
            if (auth.IsClientAuthenticationFailure)
            {
                httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"mc609\"";
                return Error(auth.Error ?? "invalid_client", auth.ErrorDescription, 401);
            }

            return Error(auth.Error ?? "invalid_request", auth.ErrorDescription);
        }

        var token = form["token"].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            return Error("invalid_request", "缺少 token。");
        }

        var hint = form["token_type_hint"].ToString();
        if (!string.IsNullOrEmpty(hint)
            && hint is not ("access_token" or "refresh_token"))
        {
            return Error("unsupported_token_type", "不支持的 token_type_hint。");
        }

        var tokenHash = SecureTokens.Hash(token);

        if (hint != "refresh_token")
        {
            var access = await accessTokens.FindAsync(tokenHash, cancellationToken);
            if (access is not null
                && string.Equals(access.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
            {
                await revocations.RevokeAccessTokenAsync(tokenHash, cancellationToken);
            }
        }

        if (hint != "access_token")
        {
            var refresh = await refreshTokens.FindAsync(tokenHash, cancellationToken);
            if (refresh is not null
                && string.Equals(refresh.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
            {
                await revocations.RevokeByFamilyAsync(refresh.FamilyId, cancellationToken);
            }
        }

        return Results.Ok();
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
