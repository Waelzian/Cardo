using System.Security.Claims;
using System.Text.Encodings.Web;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mc609.Host.Infrastructure;

/// <summary>
/// 服务端会话认证：Cookie 只携带 sid，每次请求校验会话行并读取用户。
/// 会话被撤销、过期、用户被停用或删除时立即失效。
/// </summary>
public sealed class SessionAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan JarFallbackLifetime = TimeSpan.FromDays(30);

    private readonly SessionStore sessions;
    private readonly Mc609DbContext db;
    private readonly PlatformSettingsStore settings;
    private readonly PermissionService permissions;
    private readonly AccountJarCookie jar;
    private readonly IClock clock;

    public SessionAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        SessionStore sessions,
        Mc609DbContext db,
        PlatformSettingsStore settings,
        PermissionService permissions,
        AccountJarCookie jar,
        IClock clock)
        : base(options, logger, encoder)
    {
        this.sessions = sessions;
        this.db = db;
        this.settings = settings;
        this.permissions = permissions;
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

        await RenewIfNeededAsync(session, cancellationToken);

        var permissionSnapshot = await permissions.GetAsync(user.Id, cancellationToken);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
            new(Mc609Defaults.SessionIdClaim, session.Sid.ToString()),
            new(Mc609Defaults.AuthMethodClaim, session.AuthMethod),
            new(Mc609Defaults.AuthTimeClaim, session.CreatedAt.ToUnixTimeSeconds().ToString()),
        };

        foreach (var permission in permissionSnapshot.Permissions)
        {
            claims.Add(new Claim(Mc609Defaults.PermissionClaim, permission));
        }

        foreach (var role in permissionSnapshot.Roles)
        {
            claims.Add(new Claim(Mc609Defaults.RoleClaim, role));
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

    private async Task RenewIfNeededAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (now - session.LastSeenAt < TouchInterval)
        {
            return;
        }

        var snapshot = await settings.GetAsync(cancellationToken);
        var expiresAt = now + snapshot.Security.Session.Lifetime;

        if (await sessions.TouchAsync(session.Sid, now, expiresAt, cancellationToken))
        {
            SessionCookie.Write(Context, session.Sid, expiresAt);
            jar.Refresh(Context, session.Sid, expiresAt);
        }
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
