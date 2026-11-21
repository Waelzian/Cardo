using System.Globalization;
using System.Security.Cryptography;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Identity.Security;

/// <summary>
/// 退出确认页的短期令牌。绑定当前 sid，避免 GET 或跨站 POST 直接触发退出。
/// </summary>
public sealed class LogoutConfirmToken(IDataProtectionProvider provider, IClock clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly IDataProtector protector = provider.CreateProtector("Cardo.EndSessionConfirm.v1");

    public string Create(Guid sid)
    {
        var expiresAt = clock.UtcNow.Add(Lifetime).ToUnixTimeSeconds();
        return protector.Protect($"{sid:D}|{expiresAt.ToString(CultureInfo.InvariantCulture)}");
    }

    public bool Validate(string? token, Guid sid)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        try
        {
            var payload = protector.Unprotect(token);
            var parts = payload.Split('|');
            if (parts.Length != 2
                || !Guid.TryParse(parts[0], out var tokenSid)
                || tokenSid != sid
                || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expiresAt))
            {
                return false;
            }

            return clock.UtcNow.ToUnixTimeSeconds() <= expiresAt;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
