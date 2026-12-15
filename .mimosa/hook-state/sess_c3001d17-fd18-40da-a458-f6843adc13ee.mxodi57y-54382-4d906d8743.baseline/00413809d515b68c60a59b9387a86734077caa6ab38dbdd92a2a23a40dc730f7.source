using System.Security.Cryptography;
using System.Text;
using Cardo.Shared;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Endpoints;

/// <summary>IdP 内部 API 的统一鉴权：回环/内网 + 服务令牌，失败不泄露配置细节。</summary>
internal static class InternalApiAuth
{
    public static IResult? Authorize(HttpContext context, IdpOptions options)
    {
        if (!NetworkAddresses.IsPrivateOrLoopback(context.Connection.RemoteIpAddress))
        {
            return Results.Json(
                new { code = "internal_api_restricted", message = "内部接口仅限本机或内网来源。" },
                statusCode: StatusCodes.Status403Forbidden);
        }

        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized();
        }

        var presented = header[7..].Trim();
        if (string.IsNullOrWhiteSpace(options.InternalApiToken)
            || !FixedTimeEquals(presented, options.InternalApiToken))
        {
            return Unauthorized();
        }

        return null;
    }

    private static bool FixedTimeEquals(string left, string right)
        => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left),
            Encoding.UTF8.GetBytes(right));

    private static IResult Unauthorized()
        => Results.Json(
            new { code = "internal_api_unauthorized", message = "内部接口凭据无效。" },
            statusCode: StatusCodes.Status401Unauthorized);
}
