using System.Security.Cryptography;
using System.Text;
using Isopoh.Cryptography.Argon2;

namespace Cardo.Identity.Security;

public enum PasswordVerificationResult
{
    Failed = 0,
    Success = 1,
    SuccessRehashNeeded = 2,
}

/// <summary>
/// Argon2id 密码哈希。存储格式为 PHC 字符串：
/// <c>$argon2id$v=19$m=47104,t=2,p=1$&lt;salt&gt;$&lt;hash&gt;</c>。
/// 参数随哈希一起保存，调整策略不会让已有密码失效。
/// </summary>
public sealed class Argon2PasswordHasher
{
    public const int MemoryCostKib = 47104;
    public const int TimeCost = 2;
    public const int Lanes = 1;

    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const string Algorithm = "argon2id";
    private const int Version = 19;

    public string Hash(string password)
        => HashWithSalt(password, NewSalt());

    /// <summary>生成一个可复用的盐（用于恢复码等共享参数的批量哈希）。</summary>
    public byte[] NewSalt() => RandomNumberGenerator.GetBytes(SaltSize);

    /// <summary>使用指定盐按当前参数哈希；同一盐的多个哈希可共享一次 Argon2 计算。</summary>
    public string HashWithSalt(string password, byte[] salt)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(salt);

        var hash = Compute(password, salt, MemoryCostKib, TimeCost, Lanes);

        return $"{FormatPrefix(MemoryCostKib, TimeCost, Lanes)}${ToBase64(salt)}${ToBase64(hash)}";
    }

    /// <summary>
    /// 在一组 PHC 哈希中寻找匹配项：按 (参数, 盐) 分组，每组只计算一次 Argon2id。
    /// 新恢复码共享同一盐时仅触发一次计算，旧格式各自独立盐时保持兼容验证。
    /// </summary>
    public string? FindMatching(string password, IReadOnlyList<string> encodedHashes)
    {
        if (string.IsNullOrEmpty(password) || encodedHashes.Count == 0)
        {
            return null;
        }

        var groups = new Dictionary<string, (ParsedHash Parsed, List<(string Encoded, byte[] Hash)> Items)>(
            StringComparer.Ordinal);

        foreach (var encoded in encodedHashes)
        {
            if (!TryParse(encoded, out var parsed))
            {
                continue;
            }

            var key = $"{parsed.MemoryCostKib}:{parsed.TimeCost}:{parsed.Lanes}:{ToBase64(parsed.Salt)}";
            if (!groups.TryGetValue(key, out var group))
            {
                group = (parsed, []);
                groups[key] = group;
            }

            group.Items.Add((encoded, parsed.Hash));
        }

        foreach (var group in groups.Values)
        {
            var computed = Compute(
                password,
                group.Parsed.Salt,
                group.Parsed.MemoryCostKib,
                group.Parsed.TimeCost,
                group.Parsed.Lanes);

            foreach (var item in group.Items)
            {
                if (CryptographicOperations.FixedTimeEquals(computed, item.Hash))
                {
                    return item.Encoded;
                }
            }
        }

        return null;
    }

    public PasswordVerificationResult Verify(string password, string encodedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(encodedHash))
        {
            return PasswordVerificationResult.Failed;
        }

        if (!TryParse(encodedHash, out var parsed))
        {
            return PasswordVerificationResult.Failed;
        }

        var computed = Compute(password, parsed.Salt, parsed.MemoryCostKib, parsed.TimeCost, parsed.Lanes);

        if (!CryptographicOperations.FixedTimeEquals(computed, parsed.Hash))
        {
            return PasswordVerificationResult.Failed;
        }

        var needsRehash = parsed.MemoryCostKib < MemoryCostKib
                          || parsed.TimeCost < TimeCost
                          || parsed.Lanes != Lanes;

        return needsRehash
            ? PasswordVerificationResult.SuccessRehashNeeded
            : PasswordVerificationResult.Success;
    }

    private static byte[] Compute(string password, byte[] salt, int memoryCostKib, int timeCost, int lanes)
    {
        var config = new Argon2Config
        {
            Type = Argon2Type.HybridAddressing,
            Version = Argon2Version.Nineteen,
            TimeCost = timeCost,
            MemoryCost = memoryCostKib,
            Lanes = lanes,
            Threads = lanes,
            Password = Encoding.UTF8.GetBytes(password),
            Salt = salt,
            HashLength = HashSize,
        };

        using var argon2 = new Argon2(config);
        using var result = argon2.Hash();
        return result.Buffer.ToArray();
    }

    private static string FormatPrefix(int memoryCostKib, int timeCost, int lanes)
        => $"${Algorithm}$v={Version}$m={memoryCostKib},t={timeCost},p={lanes}";

    private static bool TryParse(string encoded, out ParsedHash parsed)
    {
        parsed = default;

        var parts = encoded.Split('$');
        if (parts.Length != 6 || parts[0].Length != 0 || parts[1] != Algorithm)
        {
            return false;
        }

        if (!parts[2].StartsWith("v=", StringComparison.Ordinal)
            || !int.TryParse(parts[2].AsSpan(2), out var version)
            || version != Version)
        {
            return false;
        }

        var parameters = parts[3].Split(',');
        if (parameters.Length != 3)
        {
            return false;
        }

        if (!TryReadParameter(parameters[0], "m=", out var memoryCost)
            || !TryReadParameter(parameters[1], "t=", out var timeCost)
            || !TryReadParameter(parameters[2], "p=", out var lanes))
        {
            return false;
        }

        if (!TryFromBase64(parts[4], out var salt) || !TryFromBase64(parts[5], out var hash))
        {
            return false;
        }

        if (salt.Length == 0 || hash.Length == 0)
        {
            return false;
        }

        parsed = new ParsedHash(memoryCost, timeCost, lanes, salt, hash);
        return true;
    }

    private static bool TryReadParameter(string value, string prefix, out int result)
    {
        result = 0;
        return value.StartsWith(prefix, StringComparison.Ordinal)
               && int.TryParse(value.AsSpan(prefix.Length), out result)
               && result > 0;
    }

    private static string ToBase64(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=');

    private static bool TryFromBase64(string value, out byte[] bytes)
    {
        var padded = (value.Length % 4) switch
        {
            2 => value + "==",
            3 => value + "=",
            _ => value,
        };

        try
        {
            bytes = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }

    private readonly record struct ParsedHash(
        int MemoryCostKib,
        int TimeCost,
        int Lanes,
        byte[] Salt,
        byte[] Hash);
}
