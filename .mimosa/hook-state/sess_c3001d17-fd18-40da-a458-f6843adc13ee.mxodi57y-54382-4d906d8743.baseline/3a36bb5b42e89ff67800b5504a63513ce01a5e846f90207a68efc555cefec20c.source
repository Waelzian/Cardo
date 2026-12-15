using System.Security.Cryptography;
using System.Text;
using Cardo.Shared.Security;

namespace Cardo.Identity.Security;

/// <summary>一次性令牌的生成与摘要。明文只出现在链接里，库里只存 SHA-256。</summary>
public static class SecureTokens
{
    private const int DefaultByteLength = 32;

    public static string Create(int byteLength = DefaultByteLength)
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));

    /// <summary>摘要算法与网关共用 <see cref="TokenHash"/>，保证兑按时哈希一致。</summary>
    public static string Hash(string token) => TokenHash.Compute(token);

    public static bool FixedTimeEquals(string left, string right)
        => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left),
            Encoding.UTF8.GetBytes(right));

    private static string Base64UrlEncode(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
