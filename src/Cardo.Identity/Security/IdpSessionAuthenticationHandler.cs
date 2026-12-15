using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Security;

/// <summary>
/// 服务端会话认证：Cookie 只携带 sid，每次请求经统一会话判定校验会话、用户、
/// 管理员绝对寿命与 MFA 策略；会话被撤销、过期、用户被停用或删除时立即失效。
/// </summary>
public sealed class IdpSessionAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan JarFallbackLifetime = TimeSpan.FromDays(30);

    private readonly SessionStore sessions;
    private readonly IdpSettingsStore settings;
    private readonly SessionAuthorizationService authorization;
    private readonly SessionRevocationService sessionRevocations;
    private readonly IdpAuditEventWriter audit;
    private readonly AccountJarCookie jar;
    private readonly IClock clock;

    public IdpSessionAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        SessionStore sessions,
        IdpSettingsStore settings,
        SessionAuthorizationService authorization,
        SessionRevocationService sessionRevocations,
        IdpAuditEventWriter audit,
        AccountJarCookie jar,
        IClock clock)
        : base(options, logger, encoder)
    {
        this.sessions = sessions;
        this.settings = settings;
        this.authorization = authorization;
        this.sessionRevocations = sessionRevocations;
        this.audit = audit;
        this.jar = jar;
        this.clock = clock;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var sid = SessionCookie.Read(Context);
        if (sid is null)
        {
            return AuthenticateResult.NoResult();
        }

        var cancellationToken = Context.RequestAborted;
        var result = await authorization.AuthorizeSessionAsync(sid.Value, cancellationToken);

        if (!result.Active)
        {
            return await HandleInactiveAsync(sid.Value, result, cancellationToken);
        }

        var session = result.Session
                      ?? throw new InvalidOperationException("活跃会话判定缺少会话记录。");
        var user = result.User
                   ?? throw new InvalidOperationException("活跃会话判定缺少用户记录。");
        var snapshot = await settings.GetAsync(cancellationToken);

        if (!await RenewIfNeededAsync(session, snapshot, cancellationToken))
        {
            ClearInvalidSession(session.Sid);
            return AuthenticateResult.Fail("session_invalid");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
            new(CardoDefaults.SessionIdClaim, session.Sid.ToString()),
            new(CardoDefaults.SessionHandleClaim, session.Handle.ToString()),
            new(CardoDefaults.AuthMethodClaim, session.AuthMethod),
            new(CardoDefaults.AuthTimeClaim, session.CreatedAt.ToUnixTimeSeconds().ToString()),
        };

        if (session.ElevatedAt is { } elevatedAt)
        {
            claims.Add(new Claim(CardoDefaults.ElevatedAtClaim, elevatedAt.ToUnixTimeSeconds().ToString()));
            claims.Add(new Claim(CardoDefaults.ElevatedMethodClaim, session.ElevatedMethod ?? string.Empty));
        }

        foreach (var permission in result.Permissions)
        {
            claims.Add(new Claim(CardoDefaults.PermissionClaim, permission));
        }

        foreach (var role in result.Roles)
        {
            claims.Add(new Claim(CardoDefaults.RoleClaim, role));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        foreach (var amr in result.Amr)
        {
            claims.Add(new Claim("amr", amr));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    private async Task<AuthenticateResult> HandleInactiveAsync(
        Guid sid,
        SessionAuthorizationResult result,
        CancellationToken cancellationToken)
    {
        var session = result.Session;

        switch (result.Reason)
        {
            case "mfa_required" when session is not null:
                // 策略收紧或因子变更后，不再满足要求的会话必须同步落库撤销，不能只清 Cookie。
                await sessionRevocations.RevokeBySidAsync(session.Sid, session.UserId, cancellationToken);
                ClearInvalidSession(session.Sid);

                await audit.WriteAsync(
                    "session.mfa_revoked",
                    session.UserId,
                    result.User?.UserName,
                    "session",
                    session.Handle.ToString(),
                    """{"reason":"mfa_required"}""",
                    Context.Connection.RemoteIpAddress?.ToString(),
                    cancellationToken);

                return AuthenticateResult.Fail("mfa_required");

            case "session_absolute_expired":
            case "admin_absolute_expired":
                if (session is not null)
                {
                    await ExpireAbsoluteAsync(session, result, cancellationToken);
                }
                else
                {
                    ClearInvalidSession(sid);
                }

                return AuthenticateResult.Fail(result.Reason);

            default:
                ClearInvalidSession(sid);
                return AuthenticateResult.Fail("session_invalid");
        }
    }

    private async Task ExpireAbsoluteAsync(
        SessionRecord session,
        SessionAuthorizationResult result,
        CancellationToken cancellationToken)
    {
        var reason = result.Reason == "admin_absolute_expired" ? "admin_absolute" : "absolute";

        await sessionRevocations.RevokeBySidAsync(session.Sid, session.UserId, cancellationToken);
        ClearInvalidSession(session.Sid);

        await audit.WriteAsync(
            "session.absolute_expired",
            session.UserId,
            result.User?.UserName,
            "session",
            session.Handle.ToString(),
            JsonSerializer.Serialize(new { reason }),
            Context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
    }

    private async Task<bool> RenewIfNeededAsync(
        SessionRecord session,
        IdpSettingsSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (now - session.LastSeenAt < TouchInterval)
        {
            return true;
        }

        var expiresAt = now + snapshot.Security.Session.Lifetime;
        if (expiresAt > session.AbsoluteExpiresAt)
        {
            expiresAt = session.AbsoluteExpiresAt;
        }

        if (!await sessions.TouchAsync(session.Sid, now, expiresAt, cancellationToken))
        {
            return false;
        }

        SessionCookie.Write(Context, session.Sid, expiresAt);
        jar.Refresh(Context, session.Sid, expiresAt);
        return true;
    }

    private void ClearInvalidSession(Guid sid)
    {
        SessionCookie.Clear(Context);
        jar.Remove(Context, sid, clock.UtcNow.Add(JarFallbackLifetime));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
