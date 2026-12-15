using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Cardo.Identity.Services;

public sealed record PendingTotpEnrollment(Guid UserId, string Secret, DateTimeOffset CreatedAt);

/// <summary>
/// TOTP 绑定中间态。只保存 10 分钟，绑定成功后立即写入数据库并清除。
/// </summary>
public sealed class PendingTotpStore(IMemoryCache cache, IClock clock)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    public void Save(string scope, Guid userId, string secret)
        => cache.Set(Key(scope), new PendingTotpEnrollment(userId, secret, clock.UtcNow), Ttl);

    public PendingTotpEnrollment? Get(string scope)
        => cache.TryGetValue(Key(scope), out PendingTotpEnrollment? pending) ? pending : null;

    public void Remove(string scope) => cache.Remove(Key(scope));

    private static string Key(string scope) => $"cardo.totp-pending:{scope}";
}
