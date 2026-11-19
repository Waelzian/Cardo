using Mc609.Shared.Abstractions;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Mc609.Gateway.Services;

/// <summary>保存前调用 YARP 的配置与转换校验；失败整体回滚。</summary>
public sealed class GatewayConfigValidator(
    IConfigValidator validator,
    ITransformBuilder transforms)
{
    public async Task ValidateAsync(
        IReadOnlyList<RouteConfig> routes,
        IReadOnlyList<ClusterConfig> clusters)
    {
        var errors = new List<string>();

        foreach (var cluster in clusters)
        {
            foreach (var error in await validator.ValidateClusterAsync(cluster))
            {
                errors.Add($"集群 {cluster.ClusterId}：{error.Message}");
            }

            foreach (var error in transforms.ValidateCluster(cluster))
            {
                errors.Add($"集群 {cluster.ClusterId}：{error.Message}");
            }
        }

        foreach (var route in routes)
        {
            foreach (var error in await validator.ValidateRouteAsync(route))
            {
                errors.Add($"路由 {route.RouteId}：{error.Message}");
            }

            foreach (var error in transforms.ValidateRoute(route))
            {
                errors.Add($"路由 {route.RouteId}：{error.Message}");
            }
        }

        if (errors.Count == 0)
        {
            return;
        }

        throw BusinessErrorException.Invalid(
            "gateway_validation_failed",
            $"网关配置校验失败：{string.Join("；", errors.Take(5))}");
    }
}
