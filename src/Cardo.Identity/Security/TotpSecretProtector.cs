using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Identity.Security;

/// <summary>
/// TOTP 密钥静态加密。SQL 里只存密文，密钥环由部署环境提供
/// （见 Host 的 DataProtection:KeysPath 配置）。
/// </summary>
public sealed class TotpSecretProtector
{
    public const string ProtectorPurpose = "cardo.totp.v1";

    private readonly IDataProtector protector;

    public TotpSecretProtector(IDataProtectionProvider provider)
        => protector = provider.CreateProtector(ProtectorPurpose);

    public string Protect(string secret) => protector.Protect(secret);

    public string? Unprotect(string protectedSecret)
    {
        try
        {
            return protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
