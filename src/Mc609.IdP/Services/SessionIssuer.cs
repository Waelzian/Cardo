using Mc609.Data.Entities;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;

namespace Mc609.IdP.Services;

/// <summary>创建会话行。所有登录路径（密码、Passkey、MFA 通过后）都从这里发会话。</summary>
public sealed class SessionIssuer(
    SessionStore sessions,
    PlatformSettingsStore settings,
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

        var session = new SessionRecord(
            Sid: Guid.CreateVersion7(),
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
            ExpiresAt: now + snapshot.Security.Session.Lifetime,
            RevokedAt: null);

        await sessions.CreateAsync(session, cancellationToken);
        return session;
    }

    private static string? Truncate(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : value.Length <= maxLength ? value : value[..maxLength];
}
