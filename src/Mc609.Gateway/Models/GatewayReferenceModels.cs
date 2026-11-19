namespace Mc609.Gateway.Models;

/// <summary>引用清单的一行，供集群详情、资源/Scope 删除保护与控制台影响提示使用。</summary>
public sealed record GatewayRouteReference(
    Guid ApplicationId,
    string ApplicationName,
    string ApplicationDisplayName,
    Guid RouteId,
    string RouteName,
    string RouteDisplayName,
    string Protection,
    string? ResourceIdentifier);
