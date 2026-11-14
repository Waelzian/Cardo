using System.Security.Cryptography;
using System.Text;

namespace Mc609.IdP.Security;

/// <summary>一次性令牌的生成与摘要。明文只出现在链接里，库里只存 SHA-256。</summary>
public static class SecureTokens
{
    private const int DefaultByteLength = 32;

    public static string Create(int byteLength = DefaultByteLength)
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));

    public static string Hash(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public static bool FixedTimeEquals(string left, string right)
        => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left),
            Encoding.UTF8.GetBytes(right));

    private static string Base64UrlEncode(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
