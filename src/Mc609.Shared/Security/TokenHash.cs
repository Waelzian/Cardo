using System.Security.Cryptography;
using System.Text;

namespace Mc609.Shared.Security;

/// <summary>
/// 所有 opaque 令牌与一次性凭据的摘要算法。IdP 签发与网关兑换必须使用同一实现，
/// 否则网关按哈希查不到 IdP 写入的令牌。
/// </summary>
public static class TokenHash
{
    /// <summary>UTF-8 编码后取 SHA-256，返回小写十六进制。</summary>
    public static string Compute(string rawToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();

    /// <summary>日志与审计只展示摘要前 8 位，禁止记录明文令牌。</summary>
    public static string Hint(string rawToken)
    {
        var hash = Compute(rawToken);
        return hash.Length <= 8 ? hash : hash[..8];
    }
}
