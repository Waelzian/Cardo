using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.Shared;
using Cardo.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 控制面 API 的 Bearer 认证：通过 IdP introspection 校验 opaque token。
/// 用于非浏览器客户端；面板浏览器仍走 BFF 会话。
/// </summary>
public sealed class PanelBearerAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    PanelOidcClient oidc,
    IMemoryCache cache)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);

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

        var key = "cardo.panel.api_introspect:" + TokenHash.Compute(token);
        if (!cache.TryGetValue(key, out PanelIntrospection? introspection) || introspection is null)
        {
            introspection = await oidc.IntrospectAsync(token, Context.RequestAborted);
            cache.Set(key, introspection, CacheLifetime);
        }

        if (!introspection.Active || string.IsNullOrWhiteSpace(introspection.Subject))
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, introspection.Subject),
            new(ClaimTypes.Name, introspection.UserName ?? introspection.Subject),
            new("display_name", introspection.Name ?? introspection.UserName ?? introspection.Subject),
        };

        if (!string.IsNullOrWhiteSpace(introspection.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, introspection.Email));
        }

        if (!string.IsNullOrWhiteSpace(introspection.ClientId))
        {
            claims.Add(new Claim(CardoDefaults.ClientIdClaim, introspection.ClientId));
        }

        foreach (var scope in introspection.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            claims.Add(new Claim(CardoDefaults.ScopeClaim, scope));
        }

        foreach (var permission in introspection.Permissions)
        {
            claims.Add(new Claim(CardoDefaults.PermissionClaim, permission));
        }

        foreach (var role in introspection.Roles)
        {
            claims.Add(new Claim(CardoDefaults.RoleClaim, role));
        }

        if (introspection.AuthTime is { } authTime)
        {
            claims.Add(new Claim(CardoDefaults.AuthTimeClaim, authTime.ToUnixTimeSeconds().ToString()));
        }

        if (introspection.ElevatedAt is { } elevatedAt)
        {
            claims.Add(new Claim(CardoDefaults.ElevatedAtClaim, elevatedAt.ToUnixTimeSeconds().ToString()));
        }

        if (!string.IsNullOrWhiteSpace(introspection.ElevatedMethod))
        {
            claims.Add(new Claim(CardoDefaults.ElevatedMethodClaim, introspection.ElevatedMethod));
        }

        claims.Add(new Claim(CardoDefaults.StepUpWindowClaim, introspection.StepUpWindowSeconds.ToString()));

        if (introspection.MfaAvailable)
        {
            claims.Add(new Claim(CardoDefaults.MfaAvailableClaim, "true"));
        }

        foreach (var amr in introspection.Amr)
        {
            claims.Add(new Claim("amr", amr));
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
