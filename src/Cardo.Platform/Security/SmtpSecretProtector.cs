using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Platform.Security;

/// <summary>
/// SMTP 口令的落库加密。与 TOTP 密钥、OIDC 私钥一样走 Data Protection，
/// 保证 <c>platform_settings</c> 里不出现明文；旧明文值在读取时兼容、下次保存时加密。
/// </summary>
public sealed class SmtpSecretProtector(IDataProtectionProvider provider)
{
    private const string Purpose = "Cardo.Platform.Smtp.v1";

    /// <summary>Data Protection 载荷的固定前缀；用于区分密文与历史明文。</summary>
    private const string ProtectedPrefix = "CfDJ8";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public string Protect(string password) => protector.Protect(password);

    public bool IsProtected(string? value)
        => !string.IsNullOrEmpty(value) && value.StartsWith(ProtectedPrefix, StringComparison.Ordinal);

    /// <summary>
    /// 解密 SMTP 口令：空值原样返回，历史明文原样返回，密文无法解密时返回 null
    /// （由调用方记录告警并要求重新保存，而不是让平台启动失败）。
    /// </summary>
    public string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value) || !IsProtected(value))
        {
            return value;
        }

        try
        {
            return protector.Unprotect(value);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
