using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Host.PanelAuth;

/// <summary>面板库中 access/refresh/id token 的落库加密。浏览器永远看不到这些令牌。</summary>
public sealed class PanelTokenProtector(IDataProtectionProvider provider)
{
    public const string Purpose = "Cardo.Panel.Tokens.v1";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public string Protect(string value) => protector.Protect(value);

    public string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return protector.Unprotect(value);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}

/// <summary>登录 state/nonce/PKCE 的短时 Cookie 载体。</summary>
public sealed class PanelOidcStateProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector protector = provider.CreateProtector("Cardo.Panel.OidcState.v1");
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public string Protect(PanelOidcState state)
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(state);
        return protector.Protect(payload);
    }

    public PanelOidcState? Unprotect(string value)
    {
        try
        {
            var payload = protector.Unprotect(value);
            var state = System.Text.Json.JsonSerializer.Deserialize<PanelOidcState>(payload);

            if (state is null || state.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return null;
            }

            return state;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public static PanelOidcState Create(string returnUrl, bool stepUp, bool selectAccount)
        => new(
            State: Base64Url(RandomNumberGenerator.GetBytes(24)),
            Nonce: Base64Url(RandomNumberGenerator.GetBytes(24)),
            CodeVerifier: Base64Url(RandomNumberGenerator.GetBytes(32)),
            ReturnUrl: returnUrl,
            StepUp: stepUp,
            SelectAccount: selectAccount,
            ExpiresAt: DateTimeOffset.UtcNow.Add(Lifetime));

    public static string Challenge(string verifier)
        => Base64Url(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));

    private static string Base64Url(byte[] value)
        => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record PanelOidcState(
    string State,
    string Nonce,
    string CodeVerifier,
    string ReturnUrl,
    bool StepUp,
    bool SelectAccount,
    DateTimeOffset ExpiresAt);
