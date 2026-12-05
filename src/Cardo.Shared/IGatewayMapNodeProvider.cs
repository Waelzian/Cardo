namespace Cardo.Shared;

/// <summary>大屏飞线的网关落点；坐标为空时由 Observability 使用平台默认中心。</summary>
public sealed record GatewayMapNode(
    Guid Id,
    Guid EnvironmentId,
    string Name,
    string? RegionLabel,
    double? Longitude,
    double? Latitude);

/// <summary>由 GatewayControl 实现；Observability 不直读网关 schema。</summary>
public interface IGatewayMapNodeProvider
{
    Task<IReadOnlyList<GatewayMapNode>> GetAsync(CancellationToken cancellationToken);
}
