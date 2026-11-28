using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.GatewayControl.Security;

/// <summary>
/// 证书私钥、API Key、插件密钥、DNS/ACME 凭据的统一加密保护。
/// Data Protection 密钥环必须持久化并备份，否则历史快照密文无法解密。
/// </summary>
public sealed class GatewaySecretProtector
{
    public const string CertificatePurpose = "cardo.gateway.certificate-key.v1";
    public const string CredentialPurpose = "cardo.gateway.consumer-credential.v1";
    public const string PluginPurpose = "cardo.gateway.plugin-secret.v1";
    public const string IssuerPurpose = "cardo.gateway.certificate-issuer.v1";
    public const string PluginArchivePurpose = "cardo.gateway.plugin-archive.v1";
    public const string AgentCaPurpose = "cardo.gateway.agent-ca.v1";

    private readonly IDataProtector _certificates;
    private readonly IDataProtector _credentials;
    private readonly IDataProtector _plugins;
    private readonly IDataProtector _issuers;
    private readonly IDataProtector _pluginArchives;
    private readonly IDataProtector _agentCa;

    public GatewaySecretProtector(IDataProtectionProvider provider)
    {
        _certificates = provider.CreateProtector(CertificatePurpose);
        _credentials = provider.CreateProtector(CredentialPurpose);
        _plugins = provider.CreateProtector(PluginPurpose);
        _issuers = provider.CreateProtector(IssuerPurpose);
        _pluginArchives = provider.CreateProtector(PluginArchivePurpose);
        _agentCa = provider.CreateProtector(AgentCaPurpose);
    }

    public string ProtectCertificateKey(string plaintext) => _certificates.Protect(plaintext);

    public string UnprotectCertificateKey(string value) => _certificates.Unprotect(value);

    public byte[] ProtectPluginArchive(byte[] plaintext) => _pluginArchives.Protect(plaintext);

    public byte[] UnprotectPluginArchive(byte[] value) => _pluginArchives.Unprotect(value);

    public string ProtectAgentCa(string plaintext) => _agentCa.Protect(plaintext);

    public string UnprotectAgentCa(string value) => _agentCa.Unprotect(value);

    public string ProtectCredentialKey(string plaintext) => _credentials.Protect(plaintext);

    public string UnprotectCredentialKey(string value) => _credentials.Unprotect(value);

    public string ProtectPluginSecret(string plaintext) => _plugins.Protect(plaintext);

    public string UnprotectPluginSecret(string value) => _plugins.Unprotect(value);

    public string ProtectIssuerSecret(string plaintext) => _issuers.Protect(plaintext);

    public string UnprotectIssuerSecret(string value) => _issuers.Unprotect(value);

    /// <summary>标识用指纹：SHA-256 前 8 字节。</summary>
    public static string Fingerprint(string plaintext)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }

    public static string Hash(string plaintext)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plaintext))).ToLowerInvariant();
}
