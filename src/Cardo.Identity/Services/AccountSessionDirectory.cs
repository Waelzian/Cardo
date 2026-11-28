using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services;

/// <summary>
/// 账号 jar 的解析与落盘：把 sid 变成有效账号、剔除失效条目、选择下一个活动账号。
/// 只读取会话与用户，不负责撤销；撤销由 <see cref="AccountSessionService"/> 编排。
/// </summary>
public sealed class AccountSessionDirectory(
    AccountJarCookie jar,
    SessionStore sessions,
    UserService users,
    PermissionService permissions,
    IClock clock)
{
    private static readonly TimeSpan JarFallbackLifetime = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<AccountJarCookie.Entry>> IncludeCurrentAsync(
        HttpContext context,
        IReadOnlyList<AccountJarCookie.Entry> entries,
        Guid? currentSid,
        CancellationToken cancellationToken)
    {
        if (currentSid is null || entries.Any(entry => entry.Sid == currentSid))
        {
            return entries;
        }

        var session = await sessions.FindActiveAsync(currentSid.Value, cancellationToken);
        if (session is null)
        {
            return entries;
        }

        return entries
            .Append(new AccountJarCookie.Entry(session.UserId, session.Sid, clock.UtcNow))
            .ToList();
    }

    public async Task<IReadOnlyList<ResolvedAccount>> ResolveAsync(
        IReadOnlyList<AccountJarCookie.Entry> entries,
        CancellationToken cancellationToken)
    {
        var resolved = new List<ResolvedAccount>(entries.Count);

        foreach (var entry in entries)
        {
            var session = await sessions.FindActiveAsync(entry.Sid, cancellationToken);
            if (session is null || session.UserId != entry.UserId)
            {
                continue;
            }

            var user = await users.FindByIdAsync(session.UserId, cancellationToken);
            if (user is null || user.Status != UserStatuses.Active)
            {
                continue;
            }

            var snapshot = await permissions.GetAsync(user.Id, cancellationToken);
            resolved.Add(new ResolvedAccount(entry, session, user, snapshot.IsPlatformAdmin));
        }

        return resolved;
    }

    public void Write(HttpContext context, IReadOnlyList<ResolvedAccount> resolved)
    {
        if (resolved.Count == 0)
        {
            jar.Clear(context);
            return;
        }

        // 账号 jar 的寿命取所有账号的绝对寿命上限；用滑动 ExpiresAt 会随续期缩短。
        var expiresAt = resolved.Max(account => account.Session.AbsoluteExpiresAt);
        jar.Write(context, resolved.Select(account => account.Entry), expiresAt);
    }

    public async Task WriteWithoutSessionsAsync(
        HttpContext context,
        IReadOnlyList<AccountJarCookie.Entry> entries,
        CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            jar.Clear(context);
            return;
        }

        var expiresAt = await GetActiveExpiryAsync(context, cancellationToken);
        jar.Write(context, entries, expiresAt);
    }

    /// <summary>退出活动账号后选择下一个：只自动激活非管理账号，管理账号必须重新验证。</summary>
    public async Task<User?> ActivateNextAsync(
        HttpContext context,
        IReadOnlyList<AccountJarCookie.Entry> entries,
        CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(entries, cancellationToken);
        Write(context, resolved);

        var next = resolved
            .Where(account => !account.IsPlatformAdmin)
            .OrderByDescending(account => account.Session.LastSeenAt)
            .FirstOrDefault();

        if (next is null)
        {
            SessionCookie.Clear(context);
            return null;
        }

        SessionCookie.Write(context, next.Session.Sid, next.Session.ExpiresAt);
        return next.User;
    }

    public async Task<User?> GetActiveUserAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var sid = SessionCookie.Read(context);
        if (sid is null)
        {
            return null;
        }

        var session = await sessions.FindActiveAsync(sid.Value, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var user = await users.FindByIdAsync(session.UserId, cancellationToken);
        return user is { Status: UserStatuses.Active } ? user : null;
    }

    private async Task<DateTimeOffset> GetActiveExpiryAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var sid = SessionCookie.Read(context);
        if (sid is not null)
        {
            var session = await sessions.FindActiveAsync(sid.Value, cancellationToken);
            if (session is not null)
            {
                return session.ExpiresAt;
            }
        }

        return clock.UtcNow.Add(JarFallbackLifetime);
    }
}

public sealed record ResolvedAccount(
    AccountJarCookie.Entry Entry,
    SessionRecord Session,
    User User,
    bool IsPlatformAdmin);
