using Cardo.ServerControl.Infrastructure;

namespace Cardo.ServerControl.Services;

/// <summary>历史/最新遥测与告警分钟桶的统一读取入口；支持 Observer 与内置 PostgreSQL 存储。</summary>
public interface IServerMetricReader
{
    Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken);

    Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken);
}
