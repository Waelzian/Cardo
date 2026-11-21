using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.IdentityEdge;

/// <summary>
/// APISIX forward-auth 的内部端点。校验路由策略与 opaque 令牌，
/// 成功时返回 Authorization: Bearer &lt;内部 JWT&gt;，失败按 401/403/503 fail-closed。
/// </summary>
public static class AuthorizeEndpoint
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapInternalAuthorizeEndpoint(this IEndpointRouteBuilder app)
        => app.MapPost("/internal/authorize", HandleAsync);

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        RoutePolicyReader routes,
        IOpaqueTokenExchange exchange,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("Cardo.IdentityEdge.Authorize");
        context.Response.Headers.CacheControl = "no-store";

        var routeId = context.Request.Headers["X-Cardo-Route-Id"].ToString();
        if (string.IsNullOrWhiteSpace(routeId) || routeId.Length > 128)
        {
            return Error(StatusCodes.Status403Forbidden, "route_not_configured", "缺少路由标识。");
        }

        var policy = await routes.FindAsync(routeId, cancellationToken);
        if (policy is null
            || !policy.Enabled
            || policy.Protection != RouteProtections.Bearer
            || string.IsNullOrWhiteSpace(policy.ResourceIdentifier))
        {
            // 未知路由、停用路由与非 bearer 路由都不允许通过身份边缘。
            return Error(StatusCodes.Status403Forbidden, "route_not_configured", "路由未配置为 bearer 保护。");
        }

        var token = ReadBearerToken(context.Request);
        if (token is null)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return Error(StatusCodes.Status401Unauthorized, "invalid_token", "缺少有效的访问令牌。");
        }

        try
        {
            var result = await exchange.ExchangeAsync(
                token,
                policy.ResourceIdentifier,
                policy.RequiredScopes,
                cancellationToken);

            switch (result.Status)
            {
                case OpaqueTokenExchangeStatus.Success when result.InternalToken is not null:
                    context.Response.Headers.Authorization = $"Bearer {result.InternalToken}";
                    return Results.Empty;

                case OpaqueTokenExchangeStatus.InsufficientScope:
                    context.Response.Headers.WWWAuthenticate =
                        $"Bearer error=\"insufficient_scope\", scope=\"{string.Join(' ', result.MissingScopes)}\"";
                    return Error(StatusCodes.Status403Forbidden, "insufficient_scope", "令牌缺少必需的授权范围。");

                default:
                    context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                    return Error(StatusCodes.Status401Unauthorized, "invalid_token", "访问令牌无效或已失效。");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 数据库或签发失败必须 fail-closed，且不把内部异常与令牌内容返回给调用方。
            logger.LogError(
                ex,
                "身份边缘兑换失败：route_id={RouteId} token_hint={TokenHint}。",
                routeId,
                Cardo.Shared.Security.TokenHash.Hint(token));
            return Error(
                StatusCodes.Status503ServiceUnavailable,
                "temporarily_unavailable",
                "身份服务暂不可用。");
        }
    }

    private static string? ReadBearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = header[7..].Trim();
        return token.Length == 0 ? null : token;
    }

    private static IResult Error(int statusCode, string code, string message)
        => Results.Json(new { code, message }, JsonOptions, statusCode: statusCode);
}
