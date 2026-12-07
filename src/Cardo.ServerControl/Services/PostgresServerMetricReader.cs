using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Dapper;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>PostgreSQL 读取路径；双写期与回滚时使用。</summary>
public sealed class PostgresServerMetricReader(
    ServerAgentRuntimeStore store,
    NpgsqlDataSource dataSource) : IServerMetricReader
{
    public async Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
    {
        var rows = await store.GetSamplesAsync(serverId, from, to, rollup, cancellationToken);
        return rows.Select(ServerMetricMapping.FromRow).ToList();
    }

    public async Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var row = await store.GetLatestSampleAsync(serverId, cancellationToken);
        return row is null ? null : ServerMetricMapping.FromRow(row);
    }

    public async Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        if (serverIds.Count == 0)
        {
            return new Dictionary<Guid, List<ServerMetricPointValue>>();
        }

        var sql = metric.IsDiskPercent
            ? """
              SELECT r.server_id AS "ServerId", r.bucket_at AS "BucketAt", MAX(
                  (disk->>'usedBytes')::double precision * 100.0
                  / NULLIF((disk->>'totalBytes')::double precision, 0)) AS "Value"
              FROM server.server_metric_rollups r
              CROSS JOIN LATERAL jsonb_array_elements(r.disks) AS disk
              WHERE r.server_id = ANY(@serverIds) AND r.bucket_at >= @from AND r.bucket_at <= @to
              GROUP BY r.server_id, r.bucket_at
              ORDER BY r.server_id, r.bucket_at DESC
              """
            : $"""
              SELECT server_id AS "ServerId", bucket_at AS "BucketAt",
                     {metric.Column}::double precision AS "Value"
              FROM server.server_metric_rollups
              WHERE server_id = ANY(@serverIds) AND bucket_at >= @from AND bucket_at <= @to
              ORDER BY server_id, bucket_at DESC
              """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<ServerMetricPointValue>(new CommandDefinition(
            sql,
            new { serverIds = serverIds.ToArray(), from, to },
            cancellationToken: cancellationToken));

        return rows
            .GroupBy(x => x.ServerId)
            .ToDictionary(
                x => x.Key,
                x => x.Take(limit).ToList());
    }
}
