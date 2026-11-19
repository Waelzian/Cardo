using Mc609.Gateway.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Mc609.Gateway.Runtime;

/// <summary>
/// 网关端口来源白名单。必须在 UseForwardedHeaders 之前执行，按原始 TCP 对端判定；
/// 放在转发头之后会让 Connection.RemoteIpAddress 变成客户端地址，白名单失效。
/// </summary>
public sealed class GatewaySourceGuardMiddleware(
    RequestDelegate next,
    IOptions<GatewayRuntimeOptions> options,
    ILogger<GatewaySourceGuardMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var settings = options.Value;
        if (context.Connection.LocalPort == settings.ListenPort)
        {
            var remote = context.Connection.RemoteIpAddress;
            logger.LogDebug(
                "网关来源检查：remote={Remote} port={Port} sources={Sources}。",
                remote,
                settings.ListenPort,
                string.Join(",", settings.AllowedSources));
            if (!settings.IsAllowedSource(remote))
            {
                logger.LogWarning(
                    "拒绝非白名单来源访问网关端口：remote={Remote} port={Port} sources={Sources}。",
                    remote,
                    settings.ListenPort,
                    string.Join(",", settings.AllowedSources));
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }

        await next(context);
    }
}
