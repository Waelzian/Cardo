using System.Globalization;
using Mc609.Gateway.Configuration;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Mc609.Shared.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Model;

namespace Mc609.Gateway.Runtime;

/// <summary>
/// 网关令牌中间件，挂在 YARP 代理管线最前面。策略来自端点 metadata；
/// opaque 令牌只在这里出现，转发给上游的只有内部 JWT。
/// </summary>
public sealed class GatewayProtectionMiddleware(
    RequestDelegate next,
    IOptions<GatewayRuntimeOptions> options,
    ILogger<GatewayProtectionMiddleware> logger)
{
    private const string BearerScheme = "Bearer";

    public async Task InvokeAsync(HttpContext context, IOpaqueTokenExchange exchange)
    {
        var request = context.Request;
        var routeId = context.GetEndpoint()?.Metadata.GetMetadata<RouteModel>()?.Config.RouteId ?? "unknown";
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<GatewayRoutePolicy>();

        if (policy is null)
        {
            var missing = context.GetEndpoint()?.Metadata.GetMetadata<GatewayPolicyMissingMetadata>();
            logger.LogError(
                "路由 {RouteId} 缺少保护策略（{Reason}），请求失败关闭。",
                routeId,
                missing?.Reason ?? "端点未附加策略");
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return;
        }

        if (options.Value.StripPlatformCookies)
        {
            StripPlatformCookies(context);
        }

        // X-Forwarded 不覆盖 Port；用实际监听端口覆盖客户端注入的头，
        // 防止伪造的 X-Forwarded-Port 透传上游。YARP 按默认复制请求头转发。
        if (context.Connection.LocalPort > 0)
        {
            request.Headers["X-Forwarded-Port"] = context.Connection.LocalPort.ToString(CultureInfo.InvariantCulture);
        }

        if (!policy.IsBearer)
        {
            if (policy.StripAuthorization)
            {
                request.Headers.Remove("Authorization");
            }

            await next(context);
            return;
        }

        // CORS 预检不携带令牌，直接交给上游；Authorization 一并剥离，
        // 防止非浏览器客户端借预检把 opaque 令牌送进上游。
        if (HttpMethods.IsOptions(request.Method)
            && request.Headers.ContainsKey("Access-Control-Request-Method"))
        {
            request.Headers.Remove("Authorization");
            await next(context);
            return;
        }

        var rawToken = ReadBearerToken(request);
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            Log(routeId, policy, "missing", StatusCodes.Status401Unauthorized, context, null);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = BearerScheme;
            return;
        }

        OpaqueTokenExchangeResult result;
        try
        {
            result = await exchange.ExchangeAsync(
                rawToken,
                policy.ResourceIdentifier ?? string.Empty,
                policy.RequiredScopes,
                context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "令牌兑换后端异常：route={RouteId} client_ip={ClientIp} token={TokenHint}。",
                routeId,
                context.Connection.RemoteIpAddress,
                TokenHash.Hint(rawToken));
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        switch (result.Status)
        {
            case OpaqueTokenExchangeStatus.Success when !string.IsNullOrWhiteSpace(result.InternalToken):
                request.Headers.Authorization = $"{BearerScheme} {result.InternalToken}";
                await next(context);
                Log(routeId, policy, "success", context.Response.StatusCode, context, rawToken);
                return;

            case OpaqueTokenExchangeStatus.InsufficientScope:
                Log(routeId, policy, "insufficient_scope", StatusCodes.Status403Forbidden, context, rawToken);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.Headers.WWWAuthenticate =
                    $"Bearer error=\"insufficient_scope\", scope=\"{string.Join(' ', result.MissingScopes)}\"";
                return;

            default:
                Log(routeId, policy, "invalid", StatusCodes.Status401Unauthorized, context, rawToken);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                return;
        }
    }

    private static string? ReadBearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        const string prefix = BearerScheme + " ";
        return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? header[prefix.Length..].Trim()
            : null;
    }

    private static void StripPlatformCookies(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue("Cookie", out var cookieHeader))
        {
            return;
        }

        // 客户端可能发送多条 Cookie 头；逐条按 ';' 分割过滤后再合并回去。
        var kept = cookieHeader
            .Where(headerValue => headerValue is not null)
            .SelectMany(headerValue => headerValue!.Split(
                ';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(cookie => !IsPlatformCookie(CookieName(cookie)))
            .ToList();

        if (kept.Count == 0)
        {
            context.Request.Headers.Remove("Cookie");
            return;
        }

        context.Request.Headers.Cookie = string.Join("; ", kept);
    }

    private static string CookieName(string cookie)
    {
        var separator = cookie.IndexOf('=');
        return (separator < 0 ? cookie : cookie[..separator]).Trim();
    }

    private static bool IsPlatformCookie(string name)
        => name is Mc609Defaults.CookieName
            or Mc609Defaults.AccountJarCookieName
            or Mc609Defaults.OidcRequestCookieName;

    private void Log(
        string routeId,
        GatewayRoutePolicy policy,
        string result,
        int status,
        HttpContext context,
        string? rawToken)
        => logger.LogInformation(
            "网关令牌处理：route={RouteId} protection={Protection} result={Result} status={Status} client_ip={ClientIp} token={TokenHint}。",
            routeId,
            policy.Protection,
            result,
            status,
            context.Connection.RemoteIpAddress,
            rawToken is null ? "-" : TokenHash.Hint(rawToken));
}
