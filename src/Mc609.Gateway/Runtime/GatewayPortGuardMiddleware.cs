using Mc609.Gateway.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Mc609.Gateway.Runtime;

/// <summary>
/// 端口纵深校验。MatcherPolicy 已在端点选择阶段过滤，这里再次按端口核对端点类型，
/// 任一跨端口命中都返回 404。
/// </summary>
public sealed class GatewayPortGuardMiddleware(
    RequestDelegate next,
    IOptions<GatewayRuntimeOptions> options,
    IConfiguration configuration)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var localPort = context.Connection.LocalPort;
        var gatewayPort = options.Value.ListenPort;
        var platformPort = int.TryParse(configuration["Platform:ListenPort"], out var parsed)
            ? parsed
            : 5080;

        if (localPort == gatewayPort || localPort == platformPort)
        {
            var isGatewayPort = localPort == gatewayPort;
            var endpoint = context.GetEndpoint();
            var isGatewayEndpoint =
                endpoint?.Metadata.GetMetadata<GatewayEndpointMetadata>() is not null;

            if (isGatewayPort && (endpoint is null || !isGatewayEndpoint))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            if (!isGatewayPort && isGatewayEndpoint)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }

        await next(context);
    }
}
