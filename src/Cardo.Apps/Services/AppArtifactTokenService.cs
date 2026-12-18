using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Apps.Services;

/// <summary>制品下载令牌：Data Protection 保护 artifactId + 过期时间，无需落库。</summary>
public sealed class AppArtifactTokenService(IDataProtectionProvider provider)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(90);

    private readonly IDataProtector protector = provider.CreateProtector("Cardo.Apps.ArtifactDownload.v1");

    public string Create(Guid artifactId)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(Ttl).ToUnixTimeSeconds();
        return Base64Url(protector.Protect($"{artifactId:N}|{expiresAt}"));
    }

    public bool Validate(string? token, Guid artifactId)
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
                   && string.Equals(parts[0], artifactId.ToString("N"), StringComparison.Ordinal)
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
