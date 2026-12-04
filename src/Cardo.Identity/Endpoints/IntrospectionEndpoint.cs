using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// RFC 7662 introspection。控制面板 BFF 用客户端密钥认证后查询自己的 access token，
/// 返回用户、权限、会话 step-up 状态；不向其他客户端暴露令牌内容。
/// </summary>
public static class IntrospectionEndpoint
{
    public static void MapIntrospectionEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/connect/introspect", HandleAsync)
            .RequireRateLimiting(OidcRateLimitPolicies.Token);
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest request,
        ClientAuthenticator authenticator,
        AccessTokenStore accessTokens,
        UserService users,
        PermissionService permissions,
        SessionStore sessions,
        IdpSettingsStore settings,
        CancellationToken cancellationToken)
    {
        var form = await request.ReadFormAsync(cancellationToken);
        var auth = await authenticator.AuthenticateAsync(request, form, cancellationToken);

        if (auth.Client is null)
        {
            return Results.Json(
                new { error = auth.Error ?? "invalid_client", error_description = auth.ErrorDescription },
                statusCode: auth.IsClientAuthenticationFailure
                    ? StatusCodes.Status401Unauthorized
                    : StatusCodes.Status400BadRequest);
        }

        var token = form["token"].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.BadRequest(new { error = "invalid_request", error_description = "缺少 token。" });
        }

        var record = await accessTokens.FindActiveAsync(TokenHash.Compute(token.Trim()), cancellationToken);
        if (record is null
            || record.RevokedAt is not null
            || record.ExpiresAt <= DateTimeOffset.UtcNow
            || !string.Equals(record.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
        {
            return Results.Ok(new { active = false });
        }

        var scopes = TokenIssuer.SplitScopes(record.Scope);

        if (record.UserId is null)
        {
            return Results.Ok(new
            {
                active = true,
                client_id = record.ClientId,
                scope = record.Scope,
                exp = record.ExpiresAt.ToUnixTimeSeconds(),
                iat = record.CreatedAt.ToUnixTimeSeconds(),
                token_type = "Bearer",
            });
        }

        var user = await users.FindByIdAsync(record.UserId.Value, cancellationToken);
        if (user is null || user.Status != UserStatuses.Active)
        {
            return Results.Ok(new { active = false });
        }

        string[]? amr = null;
        DateTimeOffset? elevatedAt = null;
        string? elevatedMethod = null;

        if (record.Sid is { } sid)
        {
            var session = await sessions.FindActiveAsync(sid, cancellationToken);
            if (session is not null)
            {
                amr = session.Amr.ToArray();
                elevatedAt = session.ElevatedAt;
                elevatedMethod = session.ElevatedMethod;
            }
        }

        IReadOnlyList<string>? roles = null;
        IReadOnlyList<string>? userPermissions = null;

        // 只有首方面板令牌返回权限；其他客户端拿到的令牌无法据此调用管理面。
        if (scopes.Contains(CardoScopes.Panel, StringComparer.Ordinal))
        {
            var snapshot = await permissions.GetAsync(user.Id, cancellationToken);
            roles = snapshot.Roles;
            userPermissions = snapshot.Permissions;
        }

        var idpSettings = await settings.GetAsync(cancellationToken);
        var hasFactors = await users.HasTotpAsync(user.Id, cancellationToken)
                         || await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken);

        return Results.Ok(new
        {
            active = true,
            sub = user.Id.ToString(),
            username = user.UserName,
            name = user.DisplayName,
            email = user.Email,
            client_id = record.ClientId,
            scope = record.Scope,
            exp = record.ExpiresAt.ToUnixTimeSeconds(),
            iat = record.CreatedAt.ToUnixTimeSeconds(),
            auth_time = record.AuthTime?.ToUnixTimeSeconds(),
            amr,
            elevated_at = elevatedAt?.ToUnixTimeSeconds(),
            elevated_method = elevatedMethod,
            step_up_window_seconds = (int)Math.Round(idpSettings.Security.Session.StepUpWindow.TotalSeconds),
            mfa_available = hasFactors,
            roles,
            permissions = userPermissions,
            token_type = "Bearer",
        });
    }
}
