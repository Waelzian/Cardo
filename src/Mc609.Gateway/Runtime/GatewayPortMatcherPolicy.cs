using Mc609.Gateway.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Options;

namespace Mc609.Gateway.Runtime;

/// <summary>
/// 端点选择阶段按本地端口过滤候选。只靠进入管道后的守卫不够：
/// 平台端点会先参与全局路由匹配，网关业务路由若使用 /connect、/api 前缀会被遮蔽。
/// </summary>
public sealed class GatewayPortMatcherPolicy(
    IConfiguration configuration,
    IOptions<GatewayRuntimeOptions> options) : MatcherPolicy, IEndpointSelectorPolicy
{
    private readonly int _gatewayPort = options.Value.ListenPort;
    private readonly int _platformPort = ReadPlatformPort(configuration);

    public override int Order => 0;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => true;

    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        var localPort = httpContext.Connection.LocalPort;
        var isGatewayPort = localPort == _gatewayPort;

        if (!isGatewayPort && localPort != _platformPort)
        {
            return Task.CompletedTask;
        }

        for (var i = 0; i < candidates.Count; i++)
        {
            if (!candidates.IsValidCandidate(i))
            {
                continue;
            }

            var endpoint = candidates[i].Endpoint;
            var isGatewayEndpoint =
                endpoint.Metadata.GetMetadata<GatewayEndpointMetadata>() is not null;

            if (isGatewayPort != isGatewayEndpoint)
            {
                candidates.SetValidity(i, false);
            }
        }

        return Task.CompletedTask;
    }

    private static int ReadPlatformPort(IConfiguration configuration)
        => int.TryParse(configuration["Platform:ListenPort"], out var port) && port > 0
            ? port
            : 5080;
}
