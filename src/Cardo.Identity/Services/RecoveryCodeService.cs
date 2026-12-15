using Cardo.Platform;
using Cardo.Identity.Settings;
using System.Security.Cryptography;
using System.Text;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>
/// MFA 恢复码：首次绑定因子时生成 10 个，仅存 Argon2id 哈希；
/// 重新生成会作废旧码，明文只在生成响应中出现一次。
/// </summary>
public sealed class RecoveryCodeService(
    IdpDbContext db,
    Argon2PasswordHasher hasher,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public const int CodeCount = 10;

    private const int CodeLength = 10;

    // Crockford Base32，去掉 I、L、O、U，避免手抄歧义。
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public Task<int> CountAvailableAsync(Guid userId, CancellationToken cancellationToken)
        => db.MfaRecoveryCodes.CountAsync(
            x => x.UserId == userId && x.UsedAt == null,
            cancellationToken);

    public async Task<bool> HasAvailableAsync(Guid userId, CancellationToken cancellationToken)
        => await CountAvailableAsync(userId, cancellationToken) > 0;

    /// <summary>首次绑定因子时调用：已有任何恢复码行则不再生成，返回空列表。</summary>
    public async Task<IReadOnlyList<string>> EnsureGeneratedAsync(
        User user,
        CancellationToken cancellationToken)
    {
        var exists = await db.MfaRecoveryCodes.AnyAsync(x => x.UserId == user.Id, cancellationToken);
        if (exists)
        {
            return [];
        }

        var codes = await ReplaceAsync(user, cancellationToken);
        await audit.WriteAsync(
            "user.mfa.recovery_codes.generated",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            $$"""{"count":{{codes.Count}}}""",
            null,
            cancellationToken);

        return codes;
    }

    /// <summary>用户主动重新生成：旧码全部作废，必须已经过 reauth。</summary>
    public async Task<IReadOnlyList<string>> RegenerateAsync(
        User user,
        string? ip,
        CancellationToken cancellationToken)
    {
        var codes = await ReplaceAsync(user, cancellationToken);
        await audit.WriteAsync(
            "user.mfa.recovery_codes.regenerated",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            $$"""{"count":{{codes.Count}}}""",
            ip,
            cancellationToken);

        return codes;
    }

    public async Task<bool> VerifyAndConsumeAsync(
        User user,
        string code,
        string? ip,
        CancellationToken cancellationToken)
    {
        var normalized = Normalize(code);
        if (normalized is null)
        {
            return false;
        }

        var candidates = await db.MfaRecoveryCodes
            .AsNoTracking()
            .Where(x => x.UserId == user.Id && x.UsedAt == null)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new { x.Id, x.CodeHash })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return false;
        }

        // 新恢复码共享同一盐：FindMatching 按盐分组只计算一次 Argon2id；
        // 旧格式各自独立盐仍能兼容验证，重新生成后切换到单次计算格式。
        var matchedHash = hasher.FindMatching(
            normalized,
            candidates.Select(x => x.CodeHash).ToList());
        if (matchedHash is null)
        {
            return false;
        }

        var matched = candidates.FirstOrDefault(x => string.Equals(x.CodeHash, matchedHash, StringComparison.Ordinal));
        if (matched is null)
        {
            return false;
        }

        var now = clock.UtcNow;
        var consumed = await db.MfaRecoveryCodes
            .Where(x => x.Id == matched.Id && x.UserId == user.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.UsedAt, now), cancellationToken);

        if (consumed == 0)
        {
            return false;
        }

        await audit.WriteAsync(
            "auth.mfa.recovery_used",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            $$"""{"remaining":{{Math.Max(0, candidates.Count - 1)}}}""",
            ip,
            cancellationToken);

        return true;
    }

    public async Task RemoveAllAsync(User user, CancellationToken cancellationToken)
    {
        var rows = await db.MfaRecoveryCodes
            .Where(x => x.UserId == user.Id)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return;
        }

        db.MfaRecoveryCodes.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<string>> ReplaceAsync(User user, CancellationToken cancellationToken)
    {
        var existing = await db.MfaRecoveryCodes
            .Where(x => x.UserId == user.Id)
            .ToListAsync(cancellationToken);

        db.MfaRecoveryCodes.RemoveRange(existing);

        var now = clock.UtcNow;
        var codes = new List<string>(CodeCount);
        var rows = new List<MfaRecoveryCode>(CodeCount);
        var sharedSalt = hasher.NewSalt();

        for (var index = 0; index < CodeCount; index++)
        {
            var code = NewCode();
            codes.Add(code);
            rows.Add(new MfaRecoveryCode
            {
                Id = Guid.CreateVersion7(),
                UserId = user.Id,
                CodeHash = hasher.HashWithSalt(code, sharedSalt),
                CreatedAt = now,
            });
        }

        db.MfaRecoveryCodes.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        return codes;
    }

    private static string NewCode()
    {
        Span<char> buffer = stackalloc char[CodeLength];
        for (var index = 0; index < CodeLength; index++)
        {
            buffer[index] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(buffer);
    }

    /// <summary>允许用户输入空格或短横线；其余字符与长度不合法时直接判失败。</summary>
    private static string? Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var builder = new StringBuilder(CodeLength);
        foreach (var character in value.Trim().ToUpperInvariant())
        {
            if (character is ' ' or '-' or '_')
            {
                continue;
            }

            if (!Alphabet.Contains(character, StringComparison.Ordinal))
            {
                return null;
            }

            builder.Append(character);
        }

        return builder.Length == CodeLength ? builder.ToString() : null;
    }
}
