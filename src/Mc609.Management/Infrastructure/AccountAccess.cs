using System.Security.Claims;
using Mc609.Management.Contracts;
using Mc609.Shared;
using Microsoft.AspNetCore.Http;

namespace Mc609.Management.Infrastructure;

/// <summary>账户 API 的范围校验。浏览器会话不需要范围；Bearer 必须命中令牌里的范围。</summary>
public static class AccountAccess
{
    public static bool IsBearer(ClaimsPrincipal principal)
        => principal.HasClaim(claim => claim.Type == Mc609Defaults.ClientIdClaim);

    public static IResult? RequireScope(ClaimsPrincipal principal, string scope)
    {
        if (!IsBearer(principal) || principal.HasClaim(Mc609Defaults.ScopeClaim, scope))
        {
            return null;
        }

        return Results.Json(
            new ApiError("insufficient_scope", $"令牌缺少 {scope} 授权范围。"),
            statusCode: StatusCodes.Status403Forbidden);
    }
}
