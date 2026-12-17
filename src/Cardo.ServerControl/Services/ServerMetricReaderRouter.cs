using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 按 <c>Server:Telemetry:ReadStore</c> 选择读取端：observer（VictoriaMetrics）或 postgres。
/// 配置为 observer 但未配置时直接报错，不静默回退到另一份数据。
/// </summary>
public sealed class ServerMetricReaderRouter(
    PostgresServerMetricReader postgres,
    ObserverServerMetricReader observer,
    IOptionsMonitor<ServerTelemetryOptions> options) : IServerMetricReader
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
        if (!options.CurrentValue.ReadsObserver)
        {
            return postgres;
        }

        if (observer.IsAvailable)
        {
            return observer;
        }

        throw new BusinessErrorException(
            503,
            "telemetry_store_unavailable",
            "Server:Telemetry:ReadStore=observer，但 observe-gateway 未启用或未配置。");
    }
}
