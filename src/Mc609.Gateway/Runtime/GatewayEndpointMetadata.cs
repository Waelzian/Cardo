using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Runtime;

/// <summary>网关代理端点标记。端口守卫只认该元数据，不靠路径字符串判断。</summary>
public sealed class GatewayEndpointMetadata
{
    public static readonly GatewayEndpointMetadata Instance = new();

    private GatewayEndpointMetadata()
    {
    }
}

/// <summary>端点构建时找不到策略指纹对应的强类型策略；请求必须失败关闭。</summary>
public sealed record GatewayPolicyMissingMetadata(string Reason);

/// <summary>
/// 在 YARP 创建路由端点时把强类型策略附到端点 metadata。
/// 策略按指纹只解析一次；令牌中间件因此不在请求路径解析 JSON。
/// </summary>
public static class GatewayPolicyEndpointConvention
{
    public const string PolicyMetadataKey = "mc609.policy";

    public static void Apply(
        IEndpointConventionBuilder builder,
        RouteConfig route,
        GatewayPolicyRegistry registry,
        ILogger logger)
    {
        builder.Add(endpoint =>
        {
            endpoint.Metadata.Add(GatewayEndpointMetadata.Instance);

            if (route.Metadata is null
                || !route.Metadata.TryGetValue(PolicyMetadataKey, out var fingerprint)
                || string.IsNullOrWhiteSpace(fingerprint))
            {
                endpoint.Metadata.Add(new GatewayPolicyMissingMetadata("路由缺少 mc609.policy 指纹。"));
                logger.LogError("路由 {RouteId} 缺少 mc609.policy 指纹，网关将失败关闭。", route.RouteId);
                return;
            }

            if (registry.TryGet(fingerprint, out var policy))
            {
                endpoint.Metadata.Add(policy);
                return;
            }

            endpoint.Metadata.Add(new GatewayPolicyMissingMetadata(
                $"策略指纹 {fingerprint} 未注册。"));
            logger.LogError(
                "路由 {RouteId} 的策略指纹 {Fingerprint} 未注册，网关将失败关闭。",
                route.RouteId,
                fingerprint);
        });
    }
}
