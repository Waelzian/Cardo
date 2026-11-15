using Microsoft.AspNetCore.DataProtection;

namespace Mc609.IdP.Security;

/// <summary>签名私钥的加密保护。Data Protection 密钥环是部署环境的持久主密钥。</summary>
public sealed class SigningKeyProtector
{
    private readonly IDataProtector _protector;

    public SigningKeyProtector(IDataProtectionProvider provider)
        => _protector = provider.CreateProtector("mc609.oidc.signing-key.v1");

    public string Protect(string privateKeyPem) => _protector.Protect(privateKeyPem);

    public string Unprotect(string protectedValue) => _protector.Unprotect(protectedValue);
}
