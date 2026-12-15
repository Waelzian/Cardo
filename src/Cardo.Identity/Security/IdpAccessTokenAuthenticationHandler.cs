using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Security;

/// <summary>
/// IdP access token 认证：接受平台签发的 opaque token，要求 aud=issuer。
/// 控制面板的 BFF 转发用户令牌调用账户/管理 API；只有系统首方面板客户端且带
/// cardo.panel scope 的令牌才会获得权限声明，普通业务令牌不能借此访问身份管理面。
/// </summary>
public sealed class IdpAccessTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionAuthorizationService authorization,
    ClientStore clients,
    IdpSettingsStore settings)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = header[7..].Trim();
        if (token.Length == 0)
        {
            return AuthenticateResult.NoResult();
        }

        var cancellationToken = Context.RequestAborted;
        var result = await authorization.AuthorizeAccessTokenAsync(
            TokenHash.Compute(token),
            cancellationToken);

        if (!result.Active || result.Token is null || result.UserId is null || result.User is null)
        {
            return AuthenticateResult.Fail(result.Reason ?? "invalid_token");
        }

        var record = result.Token;
        var issuer = (await settings.GetAsync(cancellationToken)).Issuer;
        if (!string.Equals(record.ResourceIdentifier, issuer, StringComparison.Ordinal))
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var user = result.User;
        var scopes = TokenIssuer.SplitScopes(record.Scope);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
            new(CardoDefaults.ClientIdClaim, client.ClientId),
        };

        if (result.Session is { } session)
        {
            claims.Add(new Claim(CardoDefaults.SessionIdClaim, session.Sid.ToString()));
            claims.Add(new Claim(CardoDefaults.SessionHandleClaim, session.Handle.ToString()));
            claims.Add(new Claim(CardoDefaults.AuthMethodClaim, session.AuthMethod));

            if (result.ElevatedAt is { } elevatedAt)
            {
                claims.Add(new Claim(CardoDefaults.ElevatedAtClaim, elevatedAt.ToUnixTimeSeconds().ToString()));
                claims.Add(new Claim(CardoDefaults.ElevatedMethodClaim, result.ElevatedMethod ?? string.Empty));
            }
        }

        foreach (var scope in scopes)
        {
            claims.Add(new Claim(CardoDefaults.ScopeClaim, scope));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        // 只有首方面板系统客户端且带 cardo.panel 的令牌携带权限；
        // 其他 OIDC 客户端即使拿到合法令牌也无法调用管理面。
        if (client.IsSystem && scopes.Contains(CardoScopes.Panel, StringComparer.Ordinal))
        {
            claims.Add(new Claim(CardoDefaults.PanelTokenClaim, "true"));

            foreach (var permission in result.Permissions)
            {
                claims.Add(new Claim(CardoDefaults.PermissionClaim, permission));
            }

            foreach (var role in result.Roles)
            {
                claims.Add(new Claim(CardoDefaults.RoleClaim, role));
            }
        }

        if (result.AuthTime is { } authTime)
        {
            claims.Add(new Claim(CardoDefaults.AuthTimeClaim, authTime.ToUnixTimeSeconds().ToString()));
        }

        foreach (var amr in result.Amr)
        {
            claims.Add(new Claim("amr", amr));
        }

        if (result.MfaAvailable)
        {
            claims.Add(new Claim(CardoDefaults.MfaAvailableClaim, "true"));
        }

        foreach (var method in result.MfaStrengthMethods)
        {
            claims.Add(new Claim(CardoDefaults.MfaStrengthClaim, method));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        Context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
