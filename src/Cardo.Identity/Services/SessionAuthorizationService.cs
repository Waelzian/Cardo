using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>统一会话/令牌判定结果：所有认证、introspection、userinfo 与网关解析共用。</summary>
public sealed record SessionAuthorizationResult(
    bool Active,
    string? Reason,
    Guid? UserId,
    string? UserStatus,
    Guid? SessionId,
    Guid? SessionHandle,
    DateTimeOffset? SessionExpiresAt,
    DateTimeOffset? AbsoluteExpiresAt,
    DateTimeOffset? AuthTime,
    DateTimeOffset? ElevatedAt,
    string? ElevatedMethod,
    IReadOnlyList<string> Amr,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Roles,
    bool IsPlatformAdmin,
    IReadOnlyList<string> MfaStrengthMethods,
    bool MfaSatisfied,
    bool MfaAvailable,
    bool MfaRequired,
    SessionRecord? Session = null,
    AccessTokenRecord? Token = null,
    AuthUserRecord? User = null);

/// <summary>
/// 统一判定 access token、关联会话、用户状态、管理员绝对寿命与 MFA 要求。
/// 不缓存会话/令牌/因子状态，保证登出、撤销、CLI 改库与 MFA 策略变更立即生效。
/// </summary>
public sealed class SessionAuthorizationService(
    SessionStore sessions,
    AccessTokenStore accessTokens,
    IdpSettingsStore settingsStore,
    PermissionService permissions,
    IClock clock)
{
    public async Task<SessionAuthorizationResult> AuthorizeSessionAsync(
        Guid sid,
        CancellationToken cancellationToken)
    {
        var record = await sessions.FindForAuthorizationAsync(sid, cancellationToken);
        if (record is null)
        {
            return Inactive("session_invalid");
        }

        return await EvaluateSessionAsync(
            record.Session,
            record.User,
            record.HasTotp,
            record.HasPasskey,
            token: null,
            cancellationToken);
    }

    public async Task<SessionAuthorizationResult> AuthorizeAccessTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        var record = await accessTokens.FindForAuthorizationAsync(tokenHash, cancellationToken);
        if (record is null)
        {
            return Inactive("token_invalid");
        }

        var token = record.Token;
        var now = clock.UtcNow;

        if (token.RevokedAt is not null || token.ExpiresAt <= now)
        {
            return Inactive("token_invalid", token: token);
        }

        // client_credentials 令牌没有用户与会话。
        if (token.UserId is null)
        {
            return new SessionAuthorizationResult(
                Active: true,
                Reason: null,
                UserId: null,
                UserStatus: null,
                SessionId: null,
                SessionHandle: null,
                SessionExpiresAt: null,
                AbsoluteExpiresAt: null,
                AuthTime: null,
                ElevatedAt: null,
                ElevatedMethod: null,
                Amr: [],
                Permissions: [],
                Roles: [],
                IsPlatformAdmin: false,
                MfaStrengthMethods: [],
                MfaSatisfied: true,
                MfaAvailable: false,
                MfaRequired: false,
                Token: token);
        }

        if (record.Session is null
            || record.User is null
            || record.Session.UserId != token.UserId)
        {
            return Inactive("session_invalid", token: token, user: record.User);
        }

        return await EvaluateSessionAsync(
            record.Session,
            record.User,
            record.HasTotp,
            record.HasPasskey,
            token,
            cancellationToken);
    }

    private async Task<SessionAuthorizationResult> EvaluateSessionAsync(
        SessionRecord session,
        AuthUserRecord? user,
        bool hasTotp,
        bool hasPasskey,
        AccessTokenRecord? token,
        CancellationToken cancellationToken)
    {
        var settings = (await settingsStore.GetAsync(cancellationToken)).Security;
        var now = clock.UtcNow;
        var amr = session.Amr.ToArray();

        if (session.RevokedAt is not null)
        {
            return Inactive("session_revoked", session, token, user);
        }

        if (session.ExpiresAt <= now)
        {
            return Inactive("session_expired", session, token, user);
        }

        if (now >= session.AbsoluteExpiresAt
            || now >= session.CreatedAt + settings.Session.AbsoluteLifetime)
        {
            return Inactive("session_absolute_expired", session, token, user);
        }

        if (user is null || user.Status != UserStatuses.Active)
        {
            return Inactive("user_inactive", session, token, user);
        }

        var permissionSnapshot = await permissions.GetAsync(user.Id, cancellationToken);

        if (permissionSnapshot.IsPlatformAdmin
            && now >= session.CreatedAt + settings.Session.AdminAbsoluteLifetime)
        {
            return Inactive("admin_absolute_expired", session, token, user);
        }

        var availability = MfaPolicy.CheckAvailability(hasTotp, hasPasskey, settings.Mfa);
        var mfaRequired = MfaPolicy.EffectiveRequired(user.MfaRequired, settings.Mfa, availability);
        var sessionSatisfies = MfaPolicy.SatisfiesSession(amr, settings.Mfa);
        var strengthMethods = MfaPolicy.StrengthMethods(amr, session.ElevatedMethod, settings.Mfa);
        var mfaAvailable = MfaPolicy.Satisfies(availability);

        if (mfaRequired && !sessionSatisfies)
        {
            return Inactive(
                "mfa_required",
                session,
                token,
                user,
                permissionSnapshot,
                strengthMethods,
                mfaSatisfied: false,
                mfaAvailable,
                mfaRequired);
        }

        return new SessionAuthorizationResult(
            Active: true,
            Reason: null,
            UserId: user.Id,
            UserStatus: user.Status,
            SessionId: session.Sid,
            SessionHandle: session.Handle,
            SessionExpiresAt: session.ExpiresAt,
            AbsoluteExpiresAt: session.AbsoluteExpiresAt,
            AuthTime: token?.AuthTime ?? session.CreatedAt,
            ElevatedAt: session.ElevatedAt,
            ElevatedMethod: session.ElevatedMethod,
            Amr: amr,
            Permissions: permissionSnapshot.Permissions,
            Roles: permissionSnapshot.Roles,
            IsPlatformAdmin: permissionSnapshot.IsPlatformAdmin,
            MfaStrengthMethods: strengthMethods,
            MfaSatisfied: true,
            MfaAvailable: mfaAvailable,
            MfaRequired: mfaRequired,
            Session: session,
            Token: token,
            User: user);
    }

    private static SessionAuthorizationResult Inactive(
        string reason,
        SessionRecord? session = null,
        AccessTokenRecord? token = null,
        AuthUserRecord? user = null,
        Models.PermissionsSnapshot? permissionSnapshot = null,
        IReadOnlyList<string>? strengthMethods = null,
        bool mfaSatisfied = false,
        bool mfaAvailable = false,
        bool mfaRequired = false)
        => new(
            Active: false,
            Reason: reason,
            UserId: user?.Id ?? session?.UserId,
            UserStatus: user?.Status,
            SessionId: session?.Sid,
            SessionHandle: session?.Handle,
            SessionExpiresAt: session?.ExpiresAt,
            AbsoluteExpiresAt: session?.AbsoluteExpiresAt,
            AuthTime: token?.AuthTime ?? session?.CreatedAt,
            ElevatedAt: session?.ElevatedAt,
            ElevatedMethod: session?.ElevatedMethod,
            Amr: session?.Amr ?? [],
            Permissions: permissionSnapshot?.Permissions ?? [],
            Roles: permissionSnapshot?.Roles ?? [],
            IsPlatformAdmin: permissionSnapshot?.IsPlatformAdmin ?? false,
            MfaStrengthMethods: strengthMethods ?? [],
            MfaSatisfied: mfaSatisfied,
            MfaAvailable: mfaAvailable,
            MfaRequired: mfaRequired,
            Session: session,
            Token: token,
            User: user);
}
