using System.Security.Cryptography;
using OtpNet;

namespace Cardo.Identity.Security;

public sealed record TotpVerification(bool Success, long? Step);

/// <summary>TOTP 的生成与校验。密钥 160 bit，SHA1、6 位、30 秒，与常见认证器一致。</summary>
public sealed class TotpAuthenticator
{
    private const int SecretBytes = 20;

    public string GenerateSecret()
        => Base32Encoding.ToString(RandomNumberGenerator.GetBytes(SecretBytes));

    public string BuildOtpAuthUri(string issuer, string accountName, string secret)
    {
        var label = $"{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(accountName)}";
        var query = $"secret={secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits=6&period=30";
        return $"otpauth://totp/{label}?{query}";
    }

    /// <summary>
    /// 校验验证码。允许前后各一个时间步的时钟偏差；同一时间步只接受一次，防止重放。
    /// </summary>
    public TotpVerification Verify(string secret, string code, long? lastUsedStep)
    {
        var normalized = (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (normalized.Length != 6 || !normalized.All(char.IsAsciiDigit))
        {
            return new TotpVerification(false, null);
        }

        byte[] key;
        try
        {
            key = Base32Encoding.ToBytes(secret);
        }
        catch (Exception)
        {
            return new TotpVerification(false, null);
        }

        var totp = new Totp(key);
        if (!totp.VerifyTotp(normalized, out var step, new VerificationWindow(previous: 1, future: 1)))
        {
            return new TotpVerification(false, null);
        }

        if (lastUsedStep is { } used && step <= used)
        {
            return new TotpVerification(false, null);
        }

        return new TotpVerification(true, step);
    }
}
