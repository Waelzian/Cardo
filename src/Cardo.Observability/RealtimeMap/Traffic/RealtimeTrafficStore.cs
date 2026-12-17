using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardo.Observability.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>
/// 实时流查询：经 observe-gateway 查询 VictoriaLogs，聚合在存储端完成；
/// 控制面只取 Top N 与总量。
/// </summary>
public sealed partial class RealtimeTrafficStore(
    IHttpClientFactory httpFactory,
    IOptions<RealtimeMapOptions> mapOptions,
    IOptions<GatewayLogStoreOptions> logOptions,
    ILogger<RealtimeTrafficStore> logger)
{
    public const string HttpClientName = "observability-realtime-map";

    private readonly RealtimeMapOptions _map = mapOptions.Value;
    private readonly GatewayLogStoreOptions _log = logOptions.Value;

    internal Task<(
        IReadOnlyList<RealtimeTrafficRow> Rows,
        RealtimeTrafficTotals Totals,
        IReadOnlyList<RealtimeRouteRow> Routes)> QueryAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
        => QueryObserverAsync(from, to, cancellationToken);

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

}
