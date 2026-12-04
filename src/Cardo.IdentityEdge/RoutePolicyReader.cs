using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.IdentityEdge;

/// <summary>边缘使用的路由策略快照。</summary>
public sealed record EdgeRoutePolicy(
    string RouteId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes,
    bool Enabled);

/// <summary>
/// 只读 gateway.route_policies。写入方是控制面的网关模块；
/// 边缘按 route_id 查询并做短时缓存，未命中、停用或非 bearer 一律拒绝。
/// </summary>
public sealed class RoutePolicyReader(
    [FromKeyedServices("control")] NpgsqlDataSource dataSource,
    IMemoryCache cache,
    IOptions<IdentityEdgeOptions> options)
{
    private const string SelectSql = """
        SELECT route_id, protection, resource_identifier, method_scopes, enabled
        FROM gateway.route_policies
        WHERE route_id = @routeId
        """;

    private static readonly TimeSpan NegativeCacheLifetime = TimeSpan.FromSeconds(5);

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
            // 负结果同样缓存，避免随机/未知 route_id 每请求打库。
            cache.Set<EdgeRoutePolicy?>(key, null, NegativeCacheLifetime);
            return null;
        }

        var policy = new EdgeRoutePolicy(
            row.RouteId,
            row.Protection,
            row.ResourceIdentifier,
            ParseMethodScopes(row.MethodScopes),
            row.Enabled);

        // bearer 且启用的策略按配置缓存；停用/拒绝类结果只做短缓存，便于恢复。
        var lifetime = policy is { Enabled: true, Protection: RouteProtections.Bearer }
            ? TimeSpan.FromSeconds(Math.Clamp(options.Value.RoutePolicyCacheSeconds, 1, 60))
            : NegativeCacheLifetime;

        cache.Set(key, policy, lifetime);

        return policy;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseMethodScopes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        }

        try
        {
            return (JsonNode.Parse(json) as JsonObject ?? [])
                .ToDictionary(
                    x => x.Key.ToUpperInvariant(),
                    x => (IReadOnlyList<string>)((x.Value as JsonArray)?
                        .Select(item => item?.GetValue<string>())
                        .Where(item => !string.IsNullOrWhiteSpace(item))
                        .Select(item => item!)
                        .ToList() ?? []),
                    StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        }
    }

    private sealed class Row
    {
        public string RouteId { get; set; } = string.Empty;

        public string Protection { get; set; } = string.Empty;

        public string? ResourceIdentifier { get; set; }

        public string? MethodScopes { get; set; }

        public bool Enabled { get; set; }
    }
}
