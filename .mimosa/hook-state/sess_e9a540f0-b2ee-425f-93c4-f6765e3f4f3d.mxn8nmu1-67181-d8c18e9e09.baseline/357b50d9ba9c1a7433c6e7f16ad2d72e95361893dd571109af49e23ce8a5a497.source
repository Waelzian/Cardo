using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>ClickHouse 读取路径；原始样本与 1min rollup 均走同一存储。</summary>
public sealed class ClickHouseServerMetricReader(
    ServerMetricClickHouseStore store) : IServerMetricReader
{
    public bool IsAvailable => store.IsConfigured;

    public Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
        => store.GetSamplesAsync(serverId, from, to, rollup, cancellationToken);

    public Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => store.GetLatestAsync(serverId, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
        => store.QueryRollupPointsAsync(serverIds, metric, limit, from, to, cancellationToken);
}
