using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Shared;
using Cardo.Shared.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// RFC 7662 introspection。控制面板 BFF 用客户端密钥认证后查询自己的 access token，
/// 返回用户、权限、会话 step-up 状态与有效 MFA 强度信息；不向其他客户端暴露令牌内容。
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
        SessionAuthorizationService authorization,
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

        var result = await authorization.AuthorizeAccessTokenAsync(
            TokenHash.Compute(token.Trim()),
            cancellationToken);

        if (!result.Active
            || result.Token is null
            || !string.Equals(result.Token.ClientId, auth.Client.ClientId, StringComparison.Ordinal))
        {
            return Results.Ok(new { active = false });
        }

        var record = result.Token;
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
                mfa_satisfied = true,
                mfa_strength_methods = Array.Empty<string>(),
            });
        }

        var user = result.User;
        if (user is null)
        {
            return Results.Ok(new { active = false });
        }

        IReadOnlyList<string>? roles = null;
        IReadOnlyList<string>? userPermissions = null;

        // 只有首方面板系统客户端且带 cardo.panel 的令牌返回权限；
        // 其他客户端拿到的令牌无法据此调用管理面。
        if (auth.Client.IsSystem && scopes.Contains(CardoScopes.Panel, StringComparer.Ordinal))
        {
            roles = result.Roles;
            userPermissions = result.Permissions;
        }

        var idpSettings = await settings.GetAsync(cancellationToken);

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
            auth_time = result.AuthTime?.ToUnixTimeSeconds(),
            amr = result.Amr.ToArray(),
            elevated_at = result.ElevatedAt?.ToUnixTimeSeconds(),
            elevated_method = result.ElevatedMethod,
            step_up_window_seconds = (int)Math.Round(idpSettings.Security.Session.StepUpWindow.TotalSeconds),
            mfa_available = result.MfaAvailable,
            mfa_satisfied = result.MfaSatisfied,
            mfa_required = result.MfaRequired,
            mfa_strength_methods = result.MfaStrengthMethods.ToArray(),
            roles,
            permissions = userPermissions,
            token_type = "Bearer",
        });
    }
}
