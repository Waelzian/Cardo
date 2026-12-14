namespace Cardo.GatewayControl.Models;

/// <summary>边缘路由策略登记。routeId 是 APISIX 路由 ID，不是业务路由主键。</summary>
public sealed record RoutePolicyRequest(
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? MethodScopes,
    bool Enabled);

public sealed record RoutePolicyResponse(
    string RouteId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes,
    bool Enabled,
    DateTimeOffset UpdatedAt);
