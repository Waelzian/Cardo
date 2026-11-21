using Cardo.Identity.Models;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Cardo.Identity.Services;

/// <summary>
/// 登录中间态存储。挑战只活在进程内，5 分钟过期；
/// 多实例共享需要等阶段 4 的缓存与失效广播一起处理。
/// </summary>
public sealed class LoginChallengeStore(IMemoryCache cache, IClock clock)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public LoginChallenge Create(
        Guid userId,
        LoginChallengePurpose purpose,
        string authMethod,
        IReadOnlyList<string> amr,
        string? ip)
    {
        var now = clock.UtcNow;
        var challenge = new LoginChallenge(
            Guid.NewGuid(),
            userId,
            purpose,
            authMethod,
            amr,
            ip,
            now,
            now + Ttl);

        cache.Set(Key(challenge.Id), challenge, Ttl);
        return challenge;
    }

    /// <summary>读取登录中间态。有效期为创建时刻起算的绝对五分钟，不因读取续期。</summary>
    public LoginChallenge? Get(Guid id)
    {
        if (!cache.TryGetValue(Key(id), out LoginChallenge? challenge) || challenge is null)
        {
            return null;
        }

        if (challenge.ExpiresAt <= clock.UtcNow)
        {
            cache.Remove(Key(id));
            return null;
        }

        return challenge;
    }

    /// <summary>读取并消耗，用于一次性校验。</summary>
    public LoginChallenge? Take(Guid id)
    {
        if (!cache.TryGetValue(Key(id), out LoginChallenge? challenge) || challenge is null)
        {
            return null;
        }

        cache.Remove(Key(id));

        return challenge.ExpiresAt <= clock.UtcNow ? null : challenge;
    }

    public void Remove(Guid id) => cache.Remove(Key(id));

    /// <summary>IP 绑定校验。任一侧缺失时不拦截，避免代理场景误伤。</summary>
    public static bool MatchesSource(LoginChallenge challenge, string? ip)
        => string.IsNullOrEmpty(challenge.Ip)
           || string.IsNullOrEmpty(ip)
           || string.Equals(challenge.Ip, ip, StringComparison.Ordinal);

    private static string Key(Guid id) => $"cardo.login-challenge:{id:D}";
}
