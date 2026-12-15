using System.Text.Json;
using Cardo.Shared.Abstractions;
using Dapper;
using Npgsql;

namespace Cardo.Observability.GatewayMetrics;

/// <summary>网关分钟 rollup 的唯一写入方；只写低基数聚合，不写原始日志。</summary>
public sealed class GatewayMetricRollupStore(
    NpgsqlDataSource dataSource,
    IClock clock)
{
    private const string UpsertSql = """
        INSERT INTO gateway.metric_rollups (
            deployment_id, instance_id, bucket_at, requests, allowed, denied,
            redis_unavailable, idp_unavailable,
            refresh_ok, refresh_fail, refresh_locked,
            breaker_open, mapping_write_failed, reason_counts, scrape_ok, error)
        VALUES (
            @deploymentId, @instanceId, @bucketAt, @requests, @allowed, @denied,
            @redisUnavailable, @idpUnavailable,
            @refreshOk, @refreshFail, @refreshLocked,
            @breakerOpen, @mappingWriteFailed, CAST(@reasonCounts AS jsonb), @scrapeOk, @error)
        ON CONFLICT (deployment_id, instance_id, bucket_at) DO UPDATE SET
            requests = gateway.metric_rollups.requests + EXCLUDED.requests,
            allowed = gateway.metric_rollups.allowed + EXCLUDED.allowed,
            denied = gateway.metric_rollups.denied + EXCLUDED.denied,
            redis_unavailable = gateway.metric_rollups.redis_unavailable + EXCLUDED.redis_unavailable,
            idp_unavailable = gateway.metric_rollups.idp_unavailable + EXCLUDED.idp_unavailable,
            refresh_ok = gateway.metric_rollups.refresh_ok + EXCLUDED.refresh_ok,
            refresh_fail = gateway.metric_rollups.refresh_fail + EXCLUDED.refresh_fail,
            refresh_locked = gateway.metric_rollups.refresh_locked + EXCLUDED.refresh_locked,
            breaker_open = gateway.metric_rollups.breaker_open + EXCLUDED.breaker_open,
            mapping_write_failed = gateway.metric_rollups.mapping_write_failed + EXCLUDED.mapping_write_failed,
            reason_counts = (
                SELECT COALESCE(jsonb_object_agg(key, total), '{}'::jsonb)
                FROM (
                    SELECT key, SUM(value::bigint) AS total
                    FROM (
                        SELECT key, value FROM jsonb_each_text(gateway.metric_rollups.reason_counts)
                        UNION ALL
                        SELECT key, value FROM jsonb_each_text(EXCLUDED.reason_counts)
                    ) merged
                    GROUP BY key
                ) summed
            ),
            scrape_ok = EXCLUDED.scrape_ok,
            error = EXCLUDED.error
        """;

    public async Task AddAsync(
        Guid deploymentId,
        Guid instanceId,
        DateTimeOffset bucketAt,
        GatewayMetricDelta delta,
        bool scrapeOk,
        string? error,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            UpsertSql,
            new
            {
                deploymentId,
                instanceId,
                bucketAt,
                delta.Requests,
                delta.Allowed,
                delta.Denied,
                delta.RedisUnavailable,
                delta.IdpUnavailable,
                delta.RefreshOk,
                delta.RefreshFail,
                delta.RefreshLocked,
                delta.BreakerOpen,
                delta.MappingWriteFailed,
                reasonCounts = JsonSerializer.Serialize(delta.ReasonCounts),
                scrapeOk,
                error,
            },
            cancellationToken: cancellationToken));
    }

    public async Task CleanupAsync(int retentionDays, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM gateway.metric_rollups WHERE bucket_at < @cutoff",
            new { cutoff = clock.UtcNow.AddDays(-Math.Clamp(retentionDays, 1, 3650)) },
            cancellationToken: cancellationToken));
    }
}

public sealed record GatewayMetricDelta(
    long Requests,
    long Allowed,
    long Denied,
    long RedisUnavailable,
    long IdpUnavailable,
    long RefreshOk,
    long RefreshFail,
    long RefreshLocked,
    long BreakerOpen,
    long MappingWriteFailed,
    IReadOnlyDictionary<string, long> ReasonCounts)
{
    public static GatewayMetricDelta Zero { get; } = new(
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, new Dictionary<string, long>());
}
