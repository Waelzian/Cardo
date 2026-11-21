using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 账户 API 的 Bearer 认证：只接受平台签发的 opaque access token。
/// 令牌必须未过期、未撤销，所属客户端启用，且用户处于可用状态。
/// 账户 API 严格要求 aud=issuer，业务资源令牌不能调用账户 API。
/// </summary>
public sealed class AccountBearerAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly AccessTokenStore accessTokens;
    private readonly ClientStore clients;
    private readonly UserService users;
    private readonly OidcIssuerAccessor issuerAccessor;

    public AccountBearerAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        AccessTokenStore accessTokens,
        ClientStore clients,
        UserService users,
        OidcIssuerAccessor issuerAccessor)
        : base(options, logger, encoder)
    {
        this.accessTokens = accessTokens;
        this.clients = clients;
        this.users = users;
        this.issuerAccessor = issuerAccessor;
    }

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
        var record = await accessTokens.FindActiveAsync(TokenHash.Compute(token), cancellationToken);
        if (record is null || record.UserId is null)
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        if (!string.Equals(record.ResourceIdentifier, issuer, StringComparison.Ordinal))
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var user = await users.FindByIdAsync(record.UserId.Value, cancellationToken);
        if (user is null || user.Status != UserStatuses.Active)
        {
            return AuthenticateResult.Fail("invalid_token");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
            new(CardoDefaults.ClientIdClaim, client.ClientId),
        };

        foreach (var scope in TokenIssuer.SplitScopes(record.Scope))
        {
            claims.Add(new Claim(CardoDefaults.ScopeClaim, scope));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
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
