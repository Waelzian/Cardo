using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Identity.Security;

/// <summary>签名私钥的加密保护。Data Protection 密钥环是部署环境的持久主密钥。</summary>
public sealed class SigningKeyProtector
{
    /// <summary>保护用途。密钥迁移工具必须使用同一字符串。</summary>
    public const string ProtectorPurpose = "cardo.oidc.signing-key.v1";

    private readonly IDataProtector _protector;

    public SigningKeyProtector(IDataProtectionProvider provider)
        => _protector = provider.CreateProtector(ProtectorPurpose);

    public string Protect(string privateKeyPem) => _protector.Protect(privateKeyPem);

    public string Unprotect(string protectedValue) => _protector.Unprotect(protectedValue);
}
