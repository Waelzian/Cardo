using Cardo.Identity.Settings;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Cardo.IdentityEdge;

/// <summary>
/// APISIX forward-auth 的内部端点（GET）。先校验边缘共享密钥，再按路由策略与方法级 Scope
/// 校验 opaque 令牌；成功返回内部 JWT，失败按 401/403/503 fail-closed 并写审计。
/// </summary>
public static class AuthorizeEndpoint
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapInternalAuthorizeEndpoint(this IEndpointRouteBuilder app)
        => app.MapGet("/internal/authorize", HandleAsync);

    public static void MapInternalMetricsEndpoint(this IEndpointRouteBuilder app)
        => app.MapGet("/internal/metrics", MetricsAsync);

    private static IResult MetricsAsync(
        HttpContext context,
        EdgeMetrics metrics,
        IOptions<IdentityEdgeOptions> options)
    {
        // metrics 与 authorize 使用同一共享密钥，避免匿名读取内部指标。
        if (!EdgeKeyMatches(context, options.Value.EdgeSharedKey))
        {
            return Results.Json(
                new { code = "edge_unauthorized", message = "边缘调用未通过校验。" },
                statusCode: StatusCodes.Status403Forbidden);
        }

        return Results.Text(metrics.Render(), "text/plain");
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        RoutePolicyReader routes,
        IOpaqueTokenExchange exchange,
        EdgeMetrics metrics,
        IdpAuditEventWriter audit,
        IOptions<IdentityEdgeOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("Cardo.IdentityEdge.Authorize");
        context.Response.Headers.CacheControl = "no-store";
        var requestId = context.Request.Headers["X-Request-Id"].ToString();
        var method = context.Request.Headers["X-Cardo-Method"].ToString();
        method = string.IsNullOrWhiteSpace(method) ? context.Request.Method : method.ToUpperInvariant();

        if (!EdgeKeyMatches(context, options.Value.EdgeSharedKey))
        {
            metrics.Forbidden();
            await AuditAsync(audit, "edge_key_invalid", null, method, requestId, null, context, cancellationToken);
            return Error(StatusCodes.Status403Forbidden, "edge_unauthorized", "边缘调用未通过校验。");
        }

        var routeId = context.Request.Headers["X-Cardo-Route-Id"].ToString();
        if (string.IsNullOrWhiteSpace(routeId) || routeId.Length > 128)
        {
            metrics.Forbidden();
            await AuditAsync(audit, "route_missing", null, method, requestId, null, context, cancellationToken);
            return Error(StatusCodes.Status403Forbidden, "route_not_configured", "缺少路由标识。");
        }

        var policy = await routes.FindAsync(routeId, cancellationToken);
        if (policy is null
            || !policy.Enabled
            || policy.Protection != RouteProtections.Bearer
            || string.IsNullOrWhiteSpace(policy.ResourceIdentifier))
        {
            // 未知路由、停用路由与非 bearer 路由都不允许通过身份边缘。
            metrics.Forbidden();
            await AuditAsync(audit, "route_not_configured", routeId, method, requestId, null, context, cancellationToken);
            return Error(StatusCodes.Status403Forbidden, "route_not_configured", "路由未配置为 bearer 保护。");
        }

        var scopes = ResolveScopes(policy.MethodScopes, method);

        if (scopes is null)
        {
            metrics.Forbidden();
            await AuditAsync(audit, "method_not_allowed", routeId, method, requestId, null, context, cancellationToken);
            return Error(StatusCodes.Status403Forbidden, "method_not_allowed", "该请求方法没有配置授权范围。");
        }

        var token = ReadBearerToken(context.Request);
        if (token is null)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            metrics.Unauthorized();
            await AuditAsync(audit, "missing_token", routeId, method, requestId, null, context, cancellationToken);
            return Error(StatusCodes.Status401Unauthorized, "invalid_token", "缺少有效的访问令牌。");
        }

        try
        {
            var result = await exchange.ExchangeAsync(
                token,
                policy.ResourceIdentifier,
                scopes,
                cancellationToken);

            switch (result.Status)
            {
                case OpaqueTokenExchangeStatus.Success when result.InternalToken is not null:
                    context.Response.Headers.Authorization = $"Bearer {result.InternalToken}";
                    metrics.Allowed();
                    return Results.Empty;

                case OpaqueTokenExchangeStatus.InsufficientScope:
                    context.Response.Headers.WWWAuthenticate =
                        $"Bearer error=\"insufficient_scope\", scope=\"{string.Join(' ', result.MissingScopes)}\"";
                    metrics.Forbidden();
                    await AuditAsync(
                        audit,
                        "insufficient_scope",
                        routeId,
                        method,
                        requestId,
                        result.ClientId,
                        context,
                        cancellationToken);
                    return Error(StatusCodes.Status403Forbidden, "insufficient_scope", "令牌缺少必需的授权范围。");

                default:
                    context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                    metrics.Unauthorized();
                    await AuditAsync(
                        audit,
                        "invalid_token",
                        routeId,
                        method,
                        requestId,
                        result.ClientId,
                        context,
                        cancellationToken);
                    return Error(StatusCodes.Status401Unauthorized, "invalid_token", "访问令牌无效或已失效。");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 数据库或签发失败必须 fail-closed，且不把内部异常与令牌内容返回给调用方。
            logger.LogError(
                ex,
                "身份边缘兑换失败：route_id={RouteId} request_id={RequestId} token_hint={TokenHint}。",
                routeId,
                requestId,
                Cardo.Shared.Security.TokenHash.Hint(token));
            metrics.Unavailable();
            await AuditAsync(audit, "unavailable", routeId, method, requestId, null, context, cancellationToken);
            return Error(
                StatusCodes.Status503ServiceUnavailable,
                "temporarily_unavailable",
                "身份服务暂不可用。");
        }
    }

    private static IReadOnlyList<string>? ResolveScopes(
        IReadOnlyDictionary<string, IReadOnlyList<string>> methodScopes,
        string method)
    {
        // 空映射/解析失败一律 fail-closed；显式 "*" 才表示任意方法免 Scope。
        if (methodScopes.Count == 0)
        {
            return null;
        }

        if (methodScopes.TryGetValue("*", out var all))
        {
            return all;
        }

        if (methodScopes.TryGetValue(method, out var scopes))
        {
            return scopes;
        }

        // HEAD 复用 GET；OPTIONS 预检由 cors 在 rewrite 阶段短路，正常不会到达边缘。
        return method == "HEAD" && methodScopes.TryGetValue("GET", out var getScopes)
            ? getScopes
            : null;
    }

    private static bool EdgeKeyMatches(HttpContext context, string? expected)
    {
        // 未配置密钥时不允许任何请求通过（启动阶段已 fail-fast，这里再兜一层）。
        if (string.IsNullOrWhiteSpace(expected))
        {
            return false;
        }

        var provided = context.Request.Headers["X-Cardo-Edge-Key"].ToString();
        var left = Encoding.UTF8.GetBytes(provided);
        var right = Encoding.UTF8.GetBytes(expected);
        return left.Length == right.Length
               && CryptographicOperations.FixedTimeEquals(left, right);
    }

    private static Task AuditAsync(
        IdpAuditEventWriter audit,
        string reason,
        string? routeId,
        string method,
        string requestId,
        string? clientId,
        HttpContext context,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            "identity.edge.authorization_denied",
            null,
            "identity-edge",
            "gateway_route",
            routeId,
            JsonSerializer.Serialize(new
            {
                reason,
                method,
                request_id = string.IsNullOrWhiteSpace(requestId) ? null : requestId,
                client_id = clientId,
            }),
            context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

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
