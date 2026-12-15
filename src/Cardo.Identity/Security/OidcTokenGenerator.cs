using System.Security.Cryptography;
using Cardo.Identity.Security;

namespace Cardo.Identity.Security;

/// <summary>
/// OIDC 运行面令牌的生成。所有令牌都是高熵随机串，库里只存 SHA-256。
/// 前缀用于日志排查和密钥扫描，不承载权限语义。
/// </summary>
public static class OidcTokenGenerator
{
    public const string ClientSecretPrefix = "cardo_cs_";
    public const string AuthorizationCodePrefix = "cardo_code_";
    public const string AccessTokenPrefix = "cardo_at_";
    public const string RefreshTokenPrefix = "cardo_rt_";
    public const string DeviceCodePrefix = "cardo_dc_";

    private const string UserCodeAlphabet = "BCDFGHJKLMNPQRSTVWXYZ23456789";

    public static OidcClientSecretValue NewClientSecret()
    {
        var plaintext = ClientSecretPrefix + SecureTokens.Create();
        return new OidcClientSecretValue(
            plaintext,
            SecureTokens.Hash(plaintext),
            SecretHint(plaintext));
    }

    /// <summary>密钥提示只保留末尾 4 位，避免界面或日志泄露可用前缀。</summary>
    public static string SecretHint(string plaintext)
        => plaintext.Length <= 4
            ? "••••"
            : "••••" + plaintext[^4..];

    public static string NewAuthorizationCode() => AuthorizationCodePrefix + SecureTokens.Create();

    public static string NewAccessToken() => AccessTokenPrefix + SecureTokens.Create();

    public static string NewRefreshToken() => RefreshTokenPrefix + SecureTokens.Create();

    public static string NewDeviceCode() => DeviceCodePrefix + SecureTokens.Create();

    /// <summary>生成 8 位用户码，格式 XXXX-XXXX；库里存去掉连字符的形式。</summary>
    public static (string Display, string Normalized) NewUserCode()
    {
        Span<char> chars = stackalloc char[8];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = UserCodeAlphabet[RandomNumberGenerator.GetInt32(UserCodeAlphabet.Length)];
        }

        var normalized = new string(chars);
        return ($"{normalized[..4]}-{normalized[4..]}", normalized);
    }

    public static string NormalizeUserCode(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

public sealed record OidcClientSecretValue(string Plaintext, string Hash, string Hint);
