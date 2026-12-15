using System.Security.Claims;
using Cardo.Shared;

namespace Cardo.Identity.Services;

public sealed record AuthorizeSession(
    Guid UserId,
    Guid Sid,
    DateTimeOffset AuthTime,
    IReadOnlyList<string> Amr);

/// <summary>从会话认证结果读取授权流程需要的用户、会话与认证时间。</summary>
public static class AuthorizeSessionReader
{
    public static AuthorizeSession? Read(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = ParseGuid(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        var sid = ParseGuid(principal.FindFirst(CardoDefaults.SessionIdClaim)?.Value);
        var authTimeRaw = principal.FindFirst(CardoDefaults.AuthTimeClaim)?.Value;

        if (userId is null || sid is null
            || !long.TryParse(authTimeRaw, out var unixSeconds))
        {
            return null;
        }

        DateTimeOffset authTime;
        try
        {
            authTime = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }

        var amr = principal.FindAll("amr").Select(x => x.Value).ToArray();
        return new AuthorizeSession(userId.Value, sid.Value, authTime, amr);
    }

    private static Guid? ParseGuid(string? value)
        => Guid.TryParse(value, out var result) ? result : null;
}
