using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>登录挑战创建结果：挑战 ID 返回客户端，令牌只写入 HttpOnly cookie。</summary>
public sealed record LoginChallengeTicket(Guid ChallengeId, string CookieToken);

/// <summary>
/// 登录中间态存储。挑战落库，尝试次数在进程重启后仍然有效；
/// 校验必须同时匹配挑战 ID、用途与 challenge cookie 中的随机令牌。
/// </summary>
public sealed class LoginChallengeStore(CardoDbContext db, IClock clock)
{
    public const int MaxAttempts = 5;

    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public async Task<LoginChallengeTicket> CreateAsync(
        Guid userId,
        LoginChallengePurpose purpose,
        string authMethod,
        IReadOnlyList<string> amr,
        string? ip,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var token = SecureTokens.Create();
        var challenge = new LoginChallenge
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Purpose = ToStoredPurpose(purpose),
            AuthMethod = authMethod,
            Amr = amr.ToArray(),
            Ip = ip,
            CookieHash = SecureTokens.Hash(token),
            Attempts = 0,
            CreatedAt = now,
            ExpiresAt = now + Ttl,
        };

        db.LoginChallenges.Add(challenge);
        await db.SaveChangesAsync(cancellationToken);
        return new LoginChallengeTicket(challenge.Id, token);
    }

    /// <summary>读取并校验挑战；cookie 不匹配、过期或已删除都返回 null。</summary>
    public async Task<LoginChallenge?> FindAsync(
        Guid id,
        string? cookieToken,
        CancellationToken cancellationToken)
    {
        var challenge = await db.LoginChallenges
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (challenge is null)
        {
            return null;
        }

        if (challenge.ExpiresAt <= clock.UtcNow)
        {
            await RemoveAsync(id, cancellationToken);
            return null;
        }

        if (string.IsNullOrWhiteSpace(cookieToken)
            || !SecureTokens.FixedTimeEquals(SecureTokens.Hash(cookieToken), challenge.CookieHash))
        {
            return null;
        }

        return challenge;
    }

    /// <summary>累加失败次数；达到上限时删除挑战并返回 0。</summary>
    public async Task<int> RegisterFailureAsync(Guid id, CancellationToken cancellationToken)
    {
        await db.LoginChallenges
            .Where(x => x.Id == id)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.Attempts, x => x.Attempts + 1),
                cancellationToken);

        var attempts = await db.LoginChallenges
            .Where(x => x.Id == id)
            .Select(x => x.Attempts)
            .FirstOrDefaultAsync(cancellationToken);

        if (attempts >= MaxAttempts)
        {
            await RemoveAsync(id, cancellationToken);
            return 0;
        }

        return attempts;
    }

    public async Task RemoveAsync(Guid id, CancellationToken cancellationToken)
        => await db.LoginChallenges
            .Where(x => x.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
        => await db.LoginChallenges
            .Where(x => x.ExpiresAt <= clock.UtcNow)
            .ExecuteDeleteAsync(cancellationToken);

    /// <summary>IP 只作为辅助信号；cookie 绑定才是主校验。任一侧缺失时不拦截。</summary>
    public static bool MatchesSource(LoginChallenge challenge, string? ip)
        => string.IsNullOrEmpty(challenge.Ip)
           || string.IsNullOrEmpty(ip)
           || string.Equals(challenge.Ip, ip, StringComparison.Ordinal);

    public static bool IsPurpose(LoginChallenge challenge, LoginChallengePurpose purpose)
        => string.Equals(challenge.Purpose, ToStoredPurpose(purpose), StringComparison.Ordinal);

    private static string ToStoredPurpose(LoginChallengePurpose purpose)
        => purpose switch
        {
            LoginChallengePurpose.MfaEnrollment => LoginChallengePurposes.MfaEnrollment,
            _ => LoginChallengePurposes.MfaVerify,
        };
}
