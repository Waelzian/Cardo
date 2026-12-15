using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 部署修订的敏感参数加密。只在创建修订时加密、下发前解密到内存；
/// 明文不写数据库、不写日志、不出现在响应。
/// </summary>
public sealed class AppSecretProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector protector =
        provider.CreateProtector("Cardo.Apps.DeploymentSecrets.v1");

    public string Protect(IReadOnlyDictionary<string, string> secrets)
    {
        if (secrets.Count == 0)
        {
            return string.Empty;
        }

        var json = JsonSerializer.Serialize(secrets);
        return protector.Protect(Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));
    }

    public IReadOnlyDictionary<string, string> Unprotect(string ciphertext)
    {
        if (string.IsNullOrWhiteSpace(ciphertext))
        {
            return new Dictionary<string, string>();
        }

        try
        {
            var json = Encoding.UTF8.GetString(
                Convert.FromBase64String(protector.Unprotect(ciphertext)));
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new Dictionary<string, string>();
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        {
            throw new InvalidOperationException("部署修订的敏感参数无法解密。", ex);
        }
    }

    public static string Hash(string content)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
}
