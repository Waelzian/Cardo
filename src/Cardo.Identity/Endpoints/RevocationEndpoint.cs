using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>RFC 7009 撤回端点。未知令牌也返回 200，避免通过错误码探测令牌。</summary>
public static class RevocationEndpoint
{
    public static void MapRevocationEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/revocation", HandleAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.Revocation);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        ClientAuthenticator authenticator,
        AccessTokenStore accessTokens,
        RefreshTokenStore refreshTokens,
        TokenRevocationStore revocations,
        IdpAuditEventWriter audit,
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
                httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"cardo\"";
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

        var tokenHash = SecureTokens.Hash(token);
        string? revokedType = null;

        // hint 只影响查找顺序；未命中时必须再查另一类，否则会返回 200 但没有撤销。
        if (string.Equals(hint, "refresh_token", StringComparison.Ordinal))
        {
            if (await RevokeRefreshAsync())
            {
                revokedType = "refresh_token";
            }
            else if (await RevokeAccessAsync())
            {
                revokedType = "access_token";
            }
        }
        else
        {
            if (await RevokeAccessAsync())
            {
                revokedType = "access_token";
            }
            else if (await RevokeRefreshAsync())
            {
                revokedType = "refresh_token";
            }
        }

        if (revokedType is not null)
        {
            await audit.WriteAsync(
                "oidc.token.revoked",
                null,
                auth.Client.ClientId,
                "oidc_client",
                auth.Client.ClientId,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    token_type = revokedType,
                    hinted = hint.Length > 0,
                }),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);
        }

        return Results.Ok();

        async Task<bool> RevokeAccessAsync()
        {
            var access = await accessTokens.FindAsync(tokenHash, cancellationToken);
            if (access is null
                || !string.Equals(access.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
            {
                return false;
            }

            await revocations.RevokeAccessTokenAsync(tokenHash, cancellationToken);
            return true;
        }

        async Task<bool> RevokeRefreshAsync()
        {
            var refresh = await refreshTokens.FindAsync(tokenHash, cancellationToken);
            if (refresh is null
                || !string.Equals(refresh.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
            {
                return false;
            }

            await revocations.RevokeByFamilyAsync(refresh.FamilyId, cancellationToken);
            return true;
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
