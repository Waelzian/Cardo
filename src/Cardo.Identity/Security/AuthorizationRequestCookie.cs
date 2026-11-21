using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Cardo.Identity.Security;

/// <summary>
/// 授权请求的浏览器 nonce 映射：requestId → nonce。URL 只携带 request_id，
/// 另一个浏览器拿到该 URL 也无法继续。映射支持多标签页并行授权，最多 10 条。
/// </summary>
public sealed class AuthorizationRequestCookie(IDataProtectionProvider provider, IClock clock)
{
    public const int MaxEntries = 10;

    private const int PayloadVersion = 1;
    private const int MaxCookieLength = 3800;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDataProtector protector = provider.CreateProtector("Cardo.OidcRequest.v2");

    public void Write(HttpContext context, Guid requestId, string nonce, DateTimeOffset expiresAt)
    {
        var now = clock.UtcNow;
        var entries = ReadEntries(context)
            .Where(entry => entry.RequestId != requestId
                            && entry.ExpiresAt > now.ToUnixTimeSeconds())
            .Append(new RawEntry(requestId, nonce, expiresAt.ToUnixTimeSeconds()))
            .OrderBy(entry => entry.ExpiresAt)
            .TakeLast(MaxEntries)
            .ToList();

        WriteEntries(context, entries);
    }

    public bool Matches(HttpContext context, Guid requestId, string storedNonce)
    {
        if (string.IsNullOrEmpty(storedNonce))
        {
            return false;
        }

        var entry = ReadEntries(context)
            .FirstOrDefault(candidate => candidate.RequestId == requestId);

        if (entry is null)
        {
            return false;
        }

        var actual = Encoding.UTF8.GetBytes(entry.Nonce);
        var expected = Encoding.UTF8.GetBytes(storedNonce);
        return actual.Length == expected.Length
               && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public void Remove(HttpContext context, Guid requestId)
    {
        var entries = ReadEntries(context);
        if (entries.All(entry => entry.RequestId != requestId))
        {
            return;
        }

        WriteEntries(
            context,
            entries.Where(entry => entry.RequestId != requestId).ToList());
    }

    public void Clear(HttpContext context)
        => context.Response.Cookies.Delete(
            CardoDefaults.OidcRequestCookieName,
            CreateOptions(context, expiresAt: null));

    private IReadOnlyList<RawEntry> ReadEntries(HttpContext context)
    {
        var value = context.Request.Cookies[CardoDefaults.OidcRequestCookieName];
        if (string.IsNullOrEmpty(value))
        {
            return [];
        }

        try
        {
            var json = Encoding.UTF8.GetString(protector.Unprotect(WebEncoders.Base64UrlDecode(value)));
            var payload = JsonSerializer.Deserialize<Payload>(json, JsonOptions);
            if (payload is null || payload.V != PayloadVersion || payload.E is null)
            {
                return [];
            }

            var now = clock.UtcNow;
            return payload.E
                .Where(entry => entry.RequestId != Guid.Empty
                                && !string.IsNullOrEmpty(entry.Nonce)
                                && entry.ExpiresAt > now.ToUnixTimeSeconds())
                .OrderBy(entry => entry.ExpiresAt)
                .TakeLast(MaxEntries)
                .ToList();
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or ArgumentException)
        {
            return [];
        }
    }

    private void WriteEntries(HttpContext context, IReadOnlyList<RawEntry> entries)
    {
        if (entries.Count == 0)
        {
            Clear(context);
            return;
        }

        var value = Protect(entries);
        var trimmed = entries;
        while (trimmed.Count > 1 && value.Length > MaxCookieLength)
        {
            trimmed = trimmed.Skip(1).ToList();
            value = Protect(trimmed);
        }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(trimmed.Max(entry => entry.ExpiresAt));
        context.Response.Cookies.Append(
            CardoDefaults.OidcRequestCookieName,
            value,
            CreateOptions(context, expiresAt));
    }

    private string Protect(IReadOnlyList<RawEntry> entries)
    {
        var json = JsonSerializer.Serialize(new Payload(PayloadVersion, entries.ToList()), JsonOptions);
        var protectedBytes = protector.Protect(Encoding.UTF8.GetBytes(json));
        return WebEncoders.Base64UrlEncode(protectedBytes);
    }

    private static CookieOptions CreateOptions(HttpContext context, DateTimeOffset? expiresAt)
        => new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };

    private sealed record Payload(int V, List<RawEntry>? E);

    private sealed record RawEntry(
        [property: JsonPropertyName("i")] Guid RequestId,
        [property: JsonPropertyName("n")] string Nonce,
        [property: JsonPropertyName("x")] long ExpiresAt);
}
