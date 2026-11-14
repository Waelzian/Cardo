using Mc609.IdP.Models;
using Mc609.Shared.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Mc609.IdP.Services;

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
        var challenge = new LoginChallenge(
            Guid.NewGuid(),
            userId,
            purpose,
            authMethod,
            amr,
            ip,
            clock.UtcNow);

        cache.Set(Key(challenge.Id), challenge, Ttl);
        return challenge;
    }

    /// <summary>读取并续期，用于需要多步完成的流程（例如绑定 TOTP）。</summary>
    public LoginChallenge? Get(Guid id)
    {
        if (!cache.TryGetValue(Key(id), out LoginChallenge? challenge) || challenge is null)
        {
            return null;
        }

        cache.Set(Key(id), challenge, Ttl);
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
        return challenge;
    }

    public void Remove(Guid id) => cache.Remove(Key(id));

    /// <summary>IP 绑定校验。任一侧缺失时不拦截，避免代理场景误伤。</summary>
    public static bool MatchesSource(LoginChallenge challenge, string? ip)
        => string.IsNullOrEmpty(challenge.Ip)
           || string.IsNullOrEmpty(ip)
           || string.Equals(challenge.Ip, ip, StringComparison.Ordinal);

    private static string Key(Guid id) => $"mc609.login-challenge:{id:D}";
}
