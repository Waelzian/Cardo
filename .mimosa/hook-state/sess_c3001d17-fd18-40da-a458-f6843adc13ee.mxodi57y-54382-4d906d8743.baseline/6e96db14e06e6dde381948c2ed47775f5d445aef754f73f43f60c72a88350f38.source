using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.ServerControl.Services;

/// <summary>更新包下载令牌：Data Protection 保护 releaseId + 过期时间，无需落库。</summary>
public sealed class AgentUpdateTokenService(IDataProtectionProvider provider)
{
    // 令牌通过 Authorization 请求头传递；短 TTL 作为凭证泄露时的兜底。
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private readonly IDataProtector protector = provider.CreateProtector("Cardo.ServerControl.AgentUpdateDownload.v1");

    public string Create(Guid releaseId, out DateTimeOffset expiresAt)
    {
        expiresAt = DateTimeOffset.UtcNow + Ttl;
        var payload = $"{releaseId:N}|{expiresAt.ToUnixTimeSeconds()}";
        return Base64Url(protector.Protect(payload));
    }

    public bool Validate(string? token, Guid releaseId)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        try
        {
            var payload = protector.Unprotect(FromBase64Url(token));
            var parts = payload.Split('|');
            return parts.Length == 2
                   && string.Equals(parts[0], releaseId.ToString("N"), StringComparison.Ordinal)
                   && long.TryParse(parts[1], out var expiry)
                   && DateTimeOffset.UtcNow.ToUnixTimeSeconds() <= expiry;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return false;
        }
    }

    private static string Base64Url(string value)
        => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }
}
