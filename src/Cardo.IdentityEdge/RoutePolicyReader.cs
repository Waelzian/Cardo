using Cardo.Data.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.IdentityEdge;

/// <summary>边缘使用的路由策略快照。</summary>
public sealed record EdgeRoutePolicy(
    string RouteId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string> RequiredScopes,
    bool Enabled);

/// <summary>
/// 只读 gateway.route_policies。写入方是控制面的网关模块；
/// 边缘按 route_id 查询并做短时缓存，未命中、停用或非 bearer 一律拒绝。
/// </summary>
public sealed class RoutePolicyReader(
    NpgsqlDataSource dataSource,
    IMemoryCache cache,
    IOptions<IdentityEdgeOptions> options)
{
    private const string SelectSql = """
        SELECT route_id, protection, resource_identifier, required_scopes, enabled
        FROM gateway.route_policies
        WHERE route_id = @routeId
        """;

    public async Task<EdgeRoutePolicy?> FindAsync(string routeId, CancellationToken cancellationToken)
    {
        var key = $"cardo.edge.route:{routeId}";
        if (cache.TryGetValue(key, out EdgeRoutePolicy? cached))
        {
            return cached;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await Dapper.SqlMapper.QuerySingleOrDefaultAsync<Row>(
            connection,
            SelectSql,
            new { routeId });

        if (row is null)
        {
            return null;
        }

        var policy = new EdgeRoutePolicy(
            row.RouteId,
            row.Protection,
            row.ResourceIdentifier,
            row.RequiredScopes
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            row.Enabled);

        if (policy is { Enabled: true, Protection: RouteProtections.Bearer })
        {
            cache.Set(
                key,
                policy,
                TimeSpan.FromSeconds(Math.Clamp(options.Value.RoutePolicyCacheSeconds, 1, 60)));
        }

        return policy;
    }

    private sealed class Row
    {
        public string RouteId { get; set; } = string.Empty;

        public string Protection { get; set; } = string.Empty;

        public string? ResourceIdentifier { get; set; }

        public string RequiredScopes { get; set; } = string.Empty;

        public bool Enabled { get; set; }
    }
}
