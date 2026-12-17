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
/// ClickHouse 实时流查询：只拼固定 SQL，时间与条数走 HTTP 参数；
/// 聚合在 ClickHouse 内完成，控制面只取 Top N 与总量。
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

    internal async Task<(
        IReadOnlyList<RealtimeTrafficRow> Rows,
        RealtimeTrafficTotals Totals,
        IReadOnlyList<RealtimeRouteRow> Routes)> QueryAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        if (string.Equals(_log.Provider, "observer", StringComparison.OrdinalIgnoreCase))
        {
            return await QueryObserverAsync(from, to, cancellationToken);
        }

        // 三个只读查询互相独立，并行下发以压缩单帧延迟。
        var rowsTask = QueryRowsAsync(from, to, cancellationToken);
        var totalsTask = QueryTotalsAsync(from, to, cancellationToken);
        var routesTask = QueryTopRoutesAsync(from, to, cancellationToken);

        await Task.WhenAll(rowsTask, totalsTask, routesTask);

        return (rowsTask.Result, totalsTask.Result, routesTask.Result);
    }

    private async Task<IReadOnlyList<RealtimeTrafficRow>> QueryRowsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(_map.TopArcs, 1, 500);
        var sql = $$"""
            SELECT client_ip,
                   gateway_id,
                   if(status >= 400, 1, 0) AS is_attack,
                   anyLast(reject_reason) AS last_reason,
                   anyLast(request_path) AS sample_path,
                   sum(1 / greatest(sample_rate, 0.0001)) AS req_count
            FROM {{Database}}.{{Table}}
            WHERE occurred_at >= {p_from:DateTime64(3)}
              AND occurred_at <  {p_to:DateTime64(3)}
            GROUP BY client_ip, gateway_id, is_attack
            ORDER BY is_attack DESC, req_count DESC
            LIMIT {p_limit:UInt32}
            FORMAT JSONEachRow
            """;

        var body = await PostAsync(
            sql,
            new Dictionary<string, string?>
            {
                ["param_p_from"] = FormatDateTime(from),
                ["param_p_to"] = FormatDateTime(to),
                ["param_p_limit"] = limit.ToString(CultureInfo.InvariantCulture),
            },
            cancellationToken);

        var result = new List<RealtimeTrafficRow>();
        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var row = JsonSerializer.Deserialize<ArcRow>(line);
            if (row is null || string.IsNullOrWhiteSpace(row.ClientIp))
            {
                continue;
            }

            result.Add(new RealtimeTrafficRow(
                row.ClientIp,
                row.GatewayId ?? string.Empty,
                row.IsAttack != 0,
                NullIfEmpty(row.LastReason),
                NullIfEmpty(row.SamplePath),
                row.ReqCount));
        }

        return result;
    }

}
