using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 服务端会话认证：Cookie 只携带 sid，每次请求校验会话行并读取用户。
/// 会话被撤销、过期、用户被停用或删除时立即失效。
/// </summary>
public sealed class SessionAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan JarFallbackLifetime = TimeSpan.FromDays(30);

    private readonly SessionStore sessions;
    private readonly CardoDbContext db;
    private readonly PlatformSettingsStore settings;
    private readonly PermissionService permissions;
    private readonly SessionRevocationService sessionRevocations;
    private readonly AuditEventWriter audit;
    private readonly AccountJarCookie jar;
    private readonly IClock clock;

    public SessionAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        SessionStore sessions,
        CardoDbContext db,
        PlatformSettingsStore settings,
        PermissionService permissions,
        SessionRevocationService sessionRevocations,
        AuditEventWriter audit,
        AccountJarCookie jar,
        IClock clock)
        : base(options, logger, encoder)
    {
        this.sessions = sessions;
        this.db = db;
        this.settings = settings;
        this.permissions = permissions;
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
        var session = await sessions.FindActiveAsync(sid.Value, cancellationToken);
        if (session is null)
        {
            ClearInvalidSession(sid.Value);
            return AuthenticateResult.Fail("session_invalid");
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == session.UserId, cancellationToken);

        if (user is null || user.Status != UserStatuses.Active)
        {
            ClearInvalidSession(sid.Value);
            return AuthenticateResult.Fail("session_invalid");
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        var permissionSnapshot = await permissions.GetAsync(user.Id, cancellationToken);

        if (MfaPolicy.IsRequired(user, snapshot.Security)
            && !SatisfiesMfa(session, snapshot.Security.Mfa))
        {
            ClearInvalidSession(session.Sid);
            return AuthenticateResult.Fail("mfa_required");
        }

        if (IsOverAbsoluteLifetime(session, permissionSnapshot, snapshot))
        {
            await ExpireAbsoluteAsync(session, user, permissionSnapshot, cancellationToken);
            return AuthenticateResult.Fail("session_absolute_expired");
        }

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

        foreach (var permission in permissionSnapshot.Permissions)
        {
            claims.Add(new Claim(CardoDefaults.PermissionClaim, permission));
        }

        foreach (var role in permissionSnapshot.Roles)
        {
            claims.Add(new Claim(CardoDefaults.RoleClaim, role));
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        foreach (var amr in session.Amr)
        {
            claims.Add(new Claim("amr", amr));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    /// <summary>
    /// 管理员会话每次请求按当前权限判定：即使创建时不是管理员，只要当前持有
    /// platform.admin，就受管理员绝对寿命约束。
    /// </summary>
    private bool IsOverAbsoluteLifetime(
        SessionRecord session,
        PermissionsSnapshot permissionSnapshot,
        PlatformSettingsSnapshot snapshot)
    {
        var now = clock.UtcNow;

        if (now >= session.AbsoluteExpiresAt)
        {
            return true;
        }

        // 非管理员也按当前设置重算绝对寿命：设置收紧后无需等批量更新完成。
        if (now >= session.CreatedAt + snapshot.Security.Session.AbsoluteLifetime)
        {
            return true;
        }

        if (!permissionSnapshot.IsPlatformAdmin)
        {
            return false;
        }

        var adminDeadline = session.CreatedAt + snapshot.Security.Session.AdminAbsoluteLifetime;
        return now >= adminDeadline;
    }

    private async Task ExpireAbsoluteAsync(
        SessionRecord session,
        User user,
        PermissionsSnapshot permissionSnapshot,
        CancellationToken cancellationToken)
    {
        var reason = permissionSnapshot.IsPlatformAdmin ? "admin_absolute" : "absolute";

        await sessionRevocations.RevokeBySidAsync(session.Sid, session.UserId, cancellationToken);
        ClearInvalidSession(session.Sid);

        await audit.WriteAsync(
            "session.absolute_expired",
            user.Id,
            user.UserName,
            "session",
            session.Handle.ToString(),
            JsonSerializer.Serialize(new { reason }),
            Context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
    }

    private async Task<bool> RenewIfNeededAsync(
        SessionRecord session,
        PlatformSettingsSnapshot snapshot,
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

    private static bool SatisfiesMfa(SessionRecord session, MfaSettings mfa)
    {
        var hasTotp = mfa.TotpEnabled
                      && session.Amr.Contains(AuthenticationMethodReferences.Totp, StringComparer.Ordinal);
        var hasPasskey = mfa.PasskeyEnabled
                         && mfa.PasskeySatisfiesMfa
                         && session.Amr.Contains(AuthenticationMethodReferences.Passkey, StringComparer.Ordinal);

        return hasTotp || hasPasskey;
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
