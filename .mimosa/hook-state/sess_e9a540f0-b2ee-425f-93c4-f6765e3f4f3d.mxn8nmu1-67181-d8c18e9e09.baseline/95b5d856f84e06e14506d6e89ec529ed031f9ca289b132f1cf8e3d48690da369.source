using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.GatewayControl.Security;

/// <summary>
/// 部署 Admin/Viewer key 的加密保护。Data Protection 密钥环是部署环境的持久主密钥；
/// 明文只在写入与调用 Admin API 时短暂存在，API 只回显指纹。
/// </summary>
public sealed class DeploymentCredentialProtector
{
    /// <summary>保护用途。后续迁移或工具必须使用同一字符串。</summary>
    public const string ProtectorPurpose = "cardo.gateway.deployment-credential.v1";

    private readonly IDataProtector _protector;

    public DeploymentCredentialProtector(IDataProtectionProvider provider)
        => _protector = provider.CreateProtector(ProtectorPurpose);

    public string Protect(string plaintext) => _protector.Protect(plaintext);

    public string Unprotect(string protectedValue) => _protector.Unprotect(protectedValue);

    /// <summary>SHA-256 前 8 字节的十六进制，16 个字符，用于界面识别。</summary>
    public static string Fingerprint(string plaintext)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }
}
