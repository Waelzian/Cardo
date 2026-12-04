using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services;

/// <summary>RP 登出结果：Known 表示 sid 是否在 jar 中，Revoked 表示是否有活动会话被撤销。</summary>
public sealed record EndSessionResult(bool Known, bool Revoked, bool WasActive);

/// <summary>
/// 浏览器内多账号的会话编排：列出、切换、移除与退出。
/// jar 只保存凭据，活动账号仍由 <see cref="SessionCookie"/> 表示；
/// 切换到持有 platform.admin 的账号必须重新认证。
/// </summary>
public sealed class AccountSessionService(
    AccountJarCookie jar,
    AccountSessionDirectory directory,
    SessionStore sessions,
    UserService users,
    PermissionService permissions,
    SessionRevocationService revocations,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<BrowserAccount>> ListAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var currentSid = SessionCookie.Read(context);
        var entries = await directory.IncludeCurrentAsync(
            context,
            jar.Read(context),
            currentSid,
            cancellationToken);
        var resolved = await directory.ResolveAsync(entries, cancellationToken);
        directory.Write(context, resolved);

        return resolved
            .OrderByDescending(account => account.Entry.Sid == currentSid)
            .ThenByDescending(account => account.Session.LastSeenAt)
            .Select(account => new BrowserAccount(
                account.User.Id,
                account.User.UserName,
                account.User.DisplayName,
                account.Session.ExpiresAt,
                account.IsPlatformAdmin,
                account.Entry.Sid == currentSid))
            .ToList();
    }

    public async Task<AccountActivationResult> ActivateAsync(
        HttpContext context,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var entries = jar.Read(context);
        var entry = entries.FirstOrDefault(candidate => candidate.UserId == userId);
        if (entry is null)
        {
            return new AccountActivationResult(AccountActivationStatus.NotFound, null);
        }

        var session = await sessions.FindActiveAsync(entry.Sid, cancellationToken);
        var user = session is null ? null : await users.FindByIdAsync(session.UserId, cancellationToken);

        if (session is null
            || session.UserId != entry.UserId
            || user is null
            || user.Status != UserStatuses.Active)
        {
            await directory.WriteWithoutSessionsAsync(
                context,
                entries.Where(candidate => candidate.Sid != entry.Sid).ToList(),
                cancellationToken);
            return new AccountActivationResult(AccountActivationStatus.NotFound, null);
        }

        if (entry.Sid == SessionCookie.Read(context))
        {
            return new AccountActivationResult(AccountActivationStatus.Activated, user);
        }

        var snapshot = await permissions.GetAsync(user.Id, cancellationToken);
        if (snapshot.IsPlatformAdmin)
        {
            return new AccountActivationResult(AccountActivationStatus.RequiresReauth, user);
        }

        var updated = entries.Select(candidate => candidate.Sid == entry.Sid
            ? candidate with { LastUsedAt = clock.UtcNow }
            : candidate);

        SessionCookie.Write(context, entry.Sid, session.ExpiresAt);
        jar.Write(context, updated, session.ExpiresAt);

        return new AccountActivationResult(AccountActivationStatus.Activated, user);
    }

    public async Task<AccountRemovalResult> RemoveAsync(
        HttpContext context,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var entries = jar.Read(context);
        var entry = entries.FirstOrDefault(candidate => candidate.UserId == userId);
        if (entry is null)
        {
            return new AccountRemovalResult(
                false,
                await directory.GetActiveUserAsync(context, cancellationToken));
        }

        var wasActive = SessionCookie.Read(context) == entry.Sid;
        await RevokeSessionAsync(entry.Sid, entry.UserId, cancellationToken);

        var remaining = entries.Where(candidate => candidate.Sid != entry.Sid).ToList();

        if (wasActive)
        {
            return new AccountRemovalResult(
                true,
                await directory.ActivateNextAsync(context, remaining, cancellationToken));
        }

        await directory.WriteWithoutSessionsAsync(context, remaining, cancellationToken);
        return new AccountRemovalResult(
            true,
            await directory.GetActiveUserAsync(context, cancellationToken));
    }

    /// <summary>退出当前账号。若还有有效账号，自动激活最近使用的普通账号。</summary>
    public async Task<AccountRemovalResult> LogoutAsync(
        HttpContext context,
        Guid sid,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var entries = jar.Read(context);
        var wasActive = SessionCookie.Read(context) == sid;

        await RevokeSessionAsync(sid, userId, cancellationToken);
        await WriteSessionAuditAsync(context, "auth.session.logout", userId, "self_logout", cancellationToken);

        var remaining = entries.Where(candidate => candidate.Sid != sid).ToList();

        if (wasActive)
        {
            return new AccountRemovalResult(
                true,
                await directory.ActivateNextAsync(context, remaining, cancellationToken));
        }

        if (remaining.Count != entries.Count)
        {
            await directory.WriteWithoutSessionsAsync(context, remaining, cancellationToken);
        }

        return new AccountRemovalResult(
            true,
            await directory.GetActiveUserAsync(context, cancellationToken));
    }

    /// <summary>
    /// RP-Initiated Logout：只撤销 hint 指向的会话。若它是活动会话，
    /// 按退出规则切换；否则不影响当前活动账号。
    /// </summary>
    public async Task<EndSessionResult> EndSessionAsync(
        HttpContext context,
        Guid sid,
        Guid? ownerUserId,
        CancellationToken cancellationToken)
    {
        var entries = jar.Read(context);
        var wasActive = SessionCookie.Read(context) == sid;

        var revoked = await RevokeSessionAsync(sid, ownerUserId, cancellationToken);

        if (revoked)
        {
            await WriteSessionAuditAsync(
                context,
                "auth.session.endsession",
                ownerUserId ?? Guid.Empty,
                "rp_logout",
                cancellationToken);
        }

        var remaining = entries.Where(candidate => candidate.Sid != sid).ToList();

        if (wasActive)
        {
            await directory.ActivateNextAsync(context, remaining, cancellationToken);
            return new EndSessionResult(true, revoked, true);
        }

        if (remaining.Count != entries.Count)
        {
            await directory.WriteWithoutSessionsAsync(context, remaining, cancellationToken);
        }

        return new EndSessionResult(remaining.Count != entries.Count, revoked, false);
    }

    private Task<bool> RevokeSessionAsync(
        Guid sid,
        Guid? ownerUserId,
        CancellationToken cancellationToken)
        => revocations.RevokeBySidAsync(sid, ownerUserId, cancellationToken);

    /// <summary>会话撤销审计：不写 sid（sid 是访问凭据），只记录用户、原因与来源 IP。</summary>
    private Task WriteSessionAuditAsync(
        HttpContext context,
        string action,
        Guid userId,
        string reason,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            userId == Guid.Empty ? null : userId,
            null,
            "user",
            userId == Guid.Empty ? null : userId.ToString(),
            System.Text.Json.JsonSerializer.Serialize(new { reason }),
            context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
}
