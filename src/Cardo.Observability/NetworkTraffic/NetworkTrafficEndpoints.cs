using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Observability.NetworkTraffic;

/// <summary>基于 eBPF + VictoriaMetrics 的全量网络流量（L4/L7/长连接）查询与分类聚合端点。</summary>
public static class NetworkTrafficEndpoints
{
    public static void MapNetworkTrafficEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/observability/traffic")
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformRead));

        group.MapGet("/status", GetStatusAsync);
        group.MapGet("/scopes", GetScopesAsync);
        group.MapGet("/overview", GetOverviewAsync);
        group.MapGet("/series", GetSeriesAsync);
        group.MapGet("/flows", GetFlowsAsync);
    }

    private static async Task<IResult> GetStatusAsync(
        NetworkTrafficQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetStatusAsync(cancellationToken));

    private static async Task<IResult> GetScopesAsync(
        NetworkTrafficQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetScopesAsync(cancellationToken));

    private static async Task<IResult> GetOverviewAsync(
        string? window,
        string? protocol,
        string? port,
        string? direction,
        string? serviceName,
        string? serverId,
        string? iface,
        string? source,
        NetworkTrafficQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetOverviewAsync(
            window,
            new NetworkTrafficFilter(protocol, port, direction, serviceName, serverId, iface, source),
            cancellationToken));

    private static async Task<IResult> GetSeriesAsync(
        string? window,
        string? protocol,
        string? port,
        string? direction,
        string? serviceName,
        string? serverId,
        string? iface,
        string? source,
        NetworkTrafficQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetSeriesAsync(
            window,
            new NetworkTrafficFilter(protocol, port, direction, serviceName, serverId, iface, source),
            cancellationToken));

    private static async Task<IResult> GetFlowsAsync(
        string? window,
        string? groupBy,
        string? protocol,
        string? port,
        string? direction,
        string? serviceName,
        string? serverId,
        string? iface,
        string? source,
        int? limit,
        NetworkTrafficQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetFlowsAsync(
            window,
            groupBy,
            new NetworkTrafficFilter(protocol, port, direction, serviceName, serverId, iface, source),
            limit ?? 50,
            cancellationToken));
}
