using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Stores;

/// <summary>
/// 一次性令牌的签发与消耗。令牌明文不落库，查询按 SHA-256 唯一索引进行。
/// </summary>
public sealed class OneTimeTokenStore(CardoDbContext db, IClock clock)
{
    /// <summary>
    /// 为指定用户签发新令牌，并作废同一用途下尚未使用的旧令牌。
    /// 返回明文，仅用于拼接链接。
    /// </summary>
    public async Task<(string Token, OneTimeToken Record)> IssueAsync(
        string kind,
        Guid userId,
        string? email,
        TimeSpan lifetime,
        Guid? createdBy,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var previous = await db.OneTimeTokens
            .Where(x => x.UserId == userId && x.Kind == kind && x.UsedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in previous)
        {
            token.UsedAt = now;
        }

        var plaintext = SecureTokens.Create();
        var record = new OneTimeToken
        {
            Id = Guid.CreateVersion7(),
            Kind = kind,
            TokenHash = SecureTokens.Hash(plaintext),
            UserId = userId,
            Email = email,
            ExpiresAt = now + lifetime,
            CreatedAt = now,
            CreatedBy = createdBy,
        };

        db.OneTimeTokens.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        return (plaintext, record);
    }

    /// <summary>按明文查找可用令牌。过期、已使用、用途不符都返回 null。</summary>
    public async Task<OneTimeToken?> FindUsableAsync(
        string kind,
        string plaintext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plaintext))
        {
            return null;
        }

        var hash = SecureTokens.Hash(plaintext.Trim());
        var now = clock.UtcNow;

        return await db.OneTimeTokens
            .Include(x => x.User)
            .FirstOrDefaultAsync(
                x => x.TokenHash == hash && x.Kind == kind && x.UsedAt == null && x.ExpiresAt > now,
                cancellationToken);
    }

    /// <summary>标记令牌已使用。调用方负责与后续写入放在同一事务内。</summary>
    public void Consume(OneTimeToken token)
    {
        token.UsedAt = clock.UtcNow;
    }

    public async Task<DateTimeOffset?> GetPendingExpiryAsync(
        Guid userId,
        string kind,
        CancellationToken cancellationToken)
        => await db.OneTimeTokens
            .Where(x => x.UserId == userId && x.Kind == kind && x.UsedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => (DateTimeOffset?)x.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);
}
