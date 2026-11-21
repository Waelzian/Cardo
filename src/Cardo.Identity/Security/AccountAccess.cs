using System.Security.Claims;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Security;

/// <summary>账户 API 的范围校验。浏览器会话不需要范围；Bearer 必须命中令牌里的范围。</summary>
public static class AccountAccess
{
    public static bool IsBearer(ClaimsPrincipal principal)
        => principal.HasClaim(claim => claim.Type == CardoDefaults.ClientIdClaim);

    public static IResult? RequireScope(ClaimsPrincipal principal, string scope)
    {
        if (!IsBearer(principal) || principal.HasClaim(CardoDefaults.ScopeClaim, scope))
        {
            return null;
        }

        return Results.Json(
            new ApiError("insufficient_scope", $"令牌缺少 {scope} 授权范围。"),
            statusCode: StatusCodes.Status403Forbidden);
    }
}

/// <summary>账户端点的共用用户加载：只接受处于可用状态的本人账号。</summary>
public static class AccountUser
{
    public static async Task<User?> LoadActiveAsync(
        ClaimsPrincipal principal,
        UserService users,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);
        return user is { Status: UserStatuses.Active } ? user : null;
    }
}

public static class PrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var value) ? value : null;

    public static Guid? GetSessionId(this ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(CardoDefaults.SessionIdClaim), out var value) ? value : null;
}

public static class RequestContextExtensions
{
    public static string? GetClientIp(this HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString();

    public static string? GetUserAgent(this HttpContext context)
        => context.Request.Headers.UserAgent.ToString() is { Length: > 0 } value ? value : null;
}
