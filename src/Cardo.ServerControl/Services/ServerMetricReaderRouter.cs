using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 按 <c>Server:Telemetry:ReadStore</c> 选择读取端；ClickHouse 未配置时回退 PostgreSQL，
/// 保证切换配置错误不会让历史页整体不可用。
/// </summary>
public sealed class ServerMetricReaderRouter(
    PostgresServerMetricReader postgres,
    ClickHouseServerMetricReader clickHouse,
    ObserverServerMetricReader observer,
    IOptionsMonitor<ServerTelemetryOptions> options,
    ILogger<ServerMetricReaderRouter> logger) : IServerMetricReader
{
    public Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
        => Select().GetSamplesAsync(serverId, from, to, rollup, cancellationToken);

    public Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => Select().GetLatestAsync(serverId, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
        => Select().QueryRollupPointsAsync(
            serverIds,
            metric,
            limit,
            from,
            to,
            cancellationToken);

    private IServerMetricReader Select()
    {
        var current = options.CurrentValue;

        if (current.ReadsObserver)
        {
            if (observer.IsAvailable)
            {
                return observer;
            }

            logger.LogWarning("ReadStore=observer 但 Observer 未启用或未配置，已回退 PostgreSQL。");
            return postgres;
        }

        if (!current.ReadsClickHouse)
        {
            return postgres;
        }

        if (clickHouse.IsAvailable)
        {
            return clickHouse;
        }

        logger.LogWarning("ReadStore=clickhouse 但 ClickHouse 未启用或未配置，已回退 PostgreSQL。");
        return postgres;
    }
}
