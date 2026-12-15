using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>创建会话行。所有登录路径（密码、Passkey、MFA 通过后）都从这里发会话。</summary>
public sealed class SessionIssuer(
    SessionStore sessions,
    IdpSettingsStore settings,
    PermissionService permissions,
    IClock clock)
{
    public async Task<SessionRecord> IssueAsync(
        User user,
        string authMethod,
        IReadOnlyList<string> amr,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var snapshot = await settings.GetAsync(cancellationToken);
        var device = UserAgentParser.Parse(userAgent);

        // 创建时按当时权限写入绝对寿命；管理员每次请求还会按当前权限复核。
        var permissionSnapshot = await permissions.GetAsync(user.Id, cancellationToken);
        var absoluteLifetime = permissionSnapshot.IsPlatformAdmin
            ? snapshot.Security.Session.AdminAbsoluteLifetime
            : snapshot.Security.Session.AbsoluteLifetime;
        var absoluteExpiresAt = now + absoluteLifetime;
        var idleExpiresAt = now + snapshot.Security.Session.Lifetime;

        var session = new SessionRecord(
            // sid 使用 128 位随机 GUID（v4 格式），不再使用可推测时间顺序的 v7。
            Sid: Guid.NewGuid(),
            // handle 与 sid 完全解耦，只用于对外展示与撤销；泄露 handle 不能接管会话。
            Handle: Guid.NewGuid(),
            UserId: user.Id,
            Ip: Truncate(ip, 64),
            UserAgent: Truncate(userAgent, 512),
            Device: device.Device,
            Browser: device.Browser,
            Os: device.Os,
            AuthMethod: authMethod,
            Amr: amr,
            CreatedAt: now,
            LastSeenAt: now,
            ExpiresAt: idleExpiresAt < absoluteExpiresAt ? idleExpiresAt : absoluteExpiresAt,
            AbsoluteExpiresAt: absoluteExpiresAt,
            ElevatedAt: null,
            ElevatedMethod: null,
            RevokedAt: null);

        await sessions.CreateAsync(session, cancellationToken);
        return session;
    }

    private static string? Truncate(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : value.Length <= maxLength ? value : value[..maxLength];
}
