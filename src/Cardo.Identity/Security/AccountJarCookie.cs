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
/// 浏览器账号 jar：保存最多 5 个账号的 sid，活动账号仍由 <see cref="SessionCookie"/> 指向。
/// 内容经 Data Protection 加密，不向脚本暴露 sid；这里不重复保存 active sid。
/// </summary>
public sealed class AccountJarCookie(IDataProtectionProvider provider, IClock clock)
{
    public const int MaxAccounts = 5;

    private const int PayloadVersion = 1;
    private const int MaxCookieLength = 3800;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDataProtector protector = provider.CreateProtector("Cardo.AccountJar.v1");

    /// <summary>一个浏览器内保存的账号。<paramref name="LastUsedAt"/> 在加入或切换时刷新，用于淘汰。</summary>
    public sealed record Entry(Guid UserId, Guid Sid, DateTimeOffset LastUsedAt);

    public IReadOnlyList<Entry> Read(HttpContext context)
    {
        var value = context.Request.Cookies[CardoDefaults.AccountJarCookieName];
        if (string.IsNullOrEmpty(value))
        {
            return [];
        }

        try
        {
            var json = Encoding.UTF8.GetString(protector.Unprotect(WebEncoders.Base64UrlDecode(value)));
            var payload = JsonSerializer.Deserialize<Payload>(json, JsonOptions);
            if (payload is null || payload.V != PayloadVersion || payload.A is null)
            {
                return [];
            }

            return Normalize(payload.A.Select(ToEntry));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>
    /// 覆盖写入 jar。按 sid 去重、按用户只保留最近使用的一条，超过上限时淘汰最久未用的账号。
    /// 不撤销被淘汰账号的服务端会话与令牌。
    /// </summary>
    public void Write(HttpContext context, IEnumerable<Entry> entries, DateTimeOffset expiresAt)
    {
        var normalized = Normalize(entries);

        if (normalized.Count == 0)
        {
            Clear(context);
            return;
        }

        var value = Protect(normalized);
        while (normalized.Count > 1 && value.Length > MaxCookieLength)
        {
            normalized = normalized.Skip(1).ToList();
            value = Protect(normalized);
        }

        context.Response.Cookies.Append(
            CardoDefaults.AccountJarCookieName,
            value,
            CreateOptions(context, expiresAt));
    }

    /// <summary>活跃会话续期时同步 jar 的过期时间，并把当前账号标记为最近使用。</summary>
    public void Refresh(HttpContext context, Guid activeSid, DateTimeOffset expiresAt)
    {
        var entries = Read(context);
        if (entries.Count == 0)
        {
            return;
        }

        var now = clock.UtcNow;
        Write(
            context,
            entries.Select(entry => entry.Sid == activeSid
                ? entry with { LastUsedAt = now }
                : entry),
            expiresAt);
    }

    public void Remove(HttpContext context, Guid sid, DateTimeOffset expiresAt)
    {
        var entries = Read(context);
        if (entries.All(entry => entry.Sid != sid))
        {
            return;
        }

        Write(context, entries.Where(entry => entry.Sid != sid), expiresAt);
    }

    public void Clear(HttpContext context)
        => context.Response.Cookies.Delete(
            CardoDefaults.AccountJarCookieName,
            CreateOptions(context, expiresAt: null));

    private static IReadOnlyList<Entry> Normalize(IEnumerable<Entry> entries)
        => entries
            .Where(entry => entry.Sid != Guid.Empty && entry.UserId != Guid.Empty)
            .GroupBy(entry => entry.Sid)
            .Select(group => group.MaxBy(entry => entry.LastUsedAt)!)
            .GroupBy(entry => entry.UserId)
            .Select(group => group.MaxBy(entry => entry.LastUsedAt)!)
            .OrderBy(entry => entry.LastUsedAt)
            .TakeLast(MaxAccounts)
            .ToList();

    private string Protect(IReadOnlyList<Entry> entries)
    {
        var payload = new Payload(
            PayloadVersion,
            entries
                .Select(entry => new RawEntry(
                    entry.UserId,
                    entry.Sid,
                    entry.LastUsedAt.ToUnixTimeSeconds()))
                .ToList());

        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var protectedBytes = protector.Protect(Encoding.UTF8.GetBytes(json));
        return WebEncoders.Base64UrlEncode(protectedBytes);
    }

    private Entry ToEntry(RawEntry raw)
    {
        var lastUsedAt = raw.LastUsedAt > 0
            ? DateTimeOffset.FromUnixTimeSeconds(raw.LastUsedAt)
            : clock.UtcNow;

        return new Entry(raw.UserId, raw.Sid, lastUsedAt);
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

    private sealed record Payload(int V, List<RawEntry>? A);

    private sealed record RawEntry(
        [property: JsonPropertyName("u")] Guid UserId,
        [property: JsonPropertyName("s")] Guid Sid,
        [property: JsonPropertyName("t")] long LastUsedAt);
}
