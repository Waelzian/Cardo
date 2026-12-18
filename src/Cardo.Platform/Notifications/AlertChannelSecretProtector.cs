using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Platform.Notifications;

/// <summary>
/// 告警通知渠道的 URL 与签名密钥加密，以及展示用脱敏提示生成。
/// </summary>
public sealed class AlertChannelSecretProtector(IDataProtectionProvider provider)
{
    private const string Purpose = "Cardo.Platform.AlertChannel.v1";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public string Protect(string plaintext) => protector.Protect(plaintext);

    public string? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrEmpty(protectedValue))
        {
            return null;
        }

        try
        {
            return protector.Unprotect(protectedValue);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }

    public static string BuildUrlHint(Uri uri)
    {
        var path = uri.AbsolutePath;
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return $"{uri.Scheme}://{uri.Authority}";
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length <= 1)
        {
            var single = segments.Length == 1 ? MaskSegment(segments[0]) : string.Empty;
            return $"{uri.Scheme}://{uri.Authority}/{single}";
        }

        var prefix = string.Join('/', segments[..^1]);
        var maskedLast = MaskSegment(segments[^1]);
        var queryMarker = string.IsNullOrEmpty(uri.Query) ? string.Empty : "?***";
        var hint = $"{uri.Scheme}://{uri.Authority}/{prefix}/{maskedLast}{queryMarker}";
        return hint.Length <= 250 ? hint : hint[..250] + "...";
    }

    private static string MaskSegment(string segment)
    {
        if (segment.Length <= 6)
        {
            return "***";
        }

        return $"{segment[..3]}***{segment[^3..]}";
    }
}
