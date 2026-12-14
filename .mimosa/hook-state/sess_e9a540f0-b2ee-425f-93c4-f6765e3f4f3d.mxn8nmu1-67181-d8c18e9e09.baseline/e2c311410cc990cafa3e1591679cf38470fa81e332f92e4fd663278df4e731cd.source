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
public sealed class RealtimeTrafficStore(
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

    private async Task<RealtimeTrafficTotals> QueryTotalsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var sql = $$"""
            SELECT sum(1 / greatest(sample_rate, 0.0001)) AS total,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 400) AS blocked,
                   min(sample_rate) AS min_rate,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 200 AND status < 300) AS s2xx,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 300 AND status < 400) AS s3xx,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 400 AND status < 500) AS s4xx,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 500) AS s5xx
            FROM {{Database}}.{{Table}}
            WHERE occurred_at >= {p_from:DateTime64(3)}
              AND occurred_at <  {p_to:DateTime64(3)}
            FORMAT JSONEachRow
            """;

        var body = await PostAsync(
            sql,
            new Dictionary<string, string?>
            {
                ["param_p_from"] = FormatDateTime(from),
                ["param_p_to"] = FormatDateTime(to),
            },
            cancellationToken);

        var line = body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (line is null)
        {
            return RealtimeTrafficTotals.Empty;
        }

        var row = JsonSerializer.Deserialize<SummaryRow>(line);
        return row is null
            ? RealtimeTrafficTotals.Empty
            : new RealtimeTrafficTotals(
                row.Total,
                row.Blocked,
                row.MinRate,
                row.S2xx,
                row.S3xx,
                row.S4xx,
                row.S5xx);
    }

    private async Task<IReadOnlyList<RealtimeRouteRow>> QueryTopRoutesAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var sql = $$"""
            SELECT request_path AS path,
                   anyLast(route_id) AS route_id,
                   gateway_id,
                   sum(1 / greatest(sample_rate, 0.0001)) AS req_count,
                   sumIf(1 / greatest(sample_rate, 0.0001), status >= 400) AS blocked_count
            FROM {{Database}}.{{Table}}
            WHERE occurred_at >= {p_from:DateTime64(3)}
              AND occurred_at <  {p_to:DateTime64(3)}
              AND request_path != ''
            GROUP BY request_path, gateway_id
            ORDER BY req_count DESC
            LIMIT 6
            FORMAT JSONEachRow
            """;

        var body = await PostAsync(
            sql,
            new Dictionary<string, string?>
            {
                ["param_p_from"] = FormatDateTime(from),
                ["param_p_to"] = FormatDateTime(to),
            },
            cancellationToken);

        var result = new List<RealtimeRouteRow>();
        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var row = JsonSerializer.Deserialize<RouteRow>(line);
            if (row is null || string.IsNullOrWhiteSpace(row.Path))
            {
                continue;
            }

            result.Add(new RealtimeRouteRow(
                row.Path,
                row.RouteId ?? string.Empty,
                row.GatewayId ?? string.Empty,
                row.ReqCount,
                row.BlockedCount));
        }

        return result;
    }

    private async Task<string> PostAsync(
        string sql,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken cancellationToken)
    {
        var query = new Dictionary<string, string?>(parameters)
        {
            ["readonly"] = "1",
            ["max_execution_time"] = Math.Max(1, _map.QueryTimeoutMs / 1000)
                .ToString(CultureInfo.InvariantCulture),
            ["max_threads"] = "2",
            ["max_memory_usage"] = "134217728",
            ["max_result_rows"] = Math.Max(1000, _map.TopArcs * 4).ToString(CultureInfo.InvariantCulture),
            ["default_format"] = "JSONEachRow",
        };

        var url = QueryHelpers.AddQueryString(_log.Url.TrimEnd('/'), query);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(sql, Encoding.UTF8, "text/plain"),
        };

        if (!string.IsNullOrWhiteSpace(_log.Username))
        {
            request.Headers.Add("X-ClickHouse-User", _log.Username);
        }

        if (!string.IsNullOrWhiteSpace(_log.Password))
        {
            request.Headers.Add("X-ClickHouse-Key", _log.Password);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, _map.QueryTimeoutMs)));

        try
        {
            var client = httpFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "实时流量 ClickHouse 查询失败：status={Status} body={Body}",
                    (int)response.StatusCode,
                    body);

                throw new BusinessErrorException(
                    503,
                    "realtime_map_unavailable",
                    "实时流量存储查询失败。");
            }

            return body;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(
                503,
                "realtime_map_unavailable",
                "实时流量存储查询超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(
                503,
                "realtime_map_unavailable",
                "实时流量存储暂不可用。");
        }
    }

    private string Database => string.IsNullOrWhiteSpace(_log.Database) ? "cardo" : _log.Database;

    private string Table => string.IsNullOrWhiteSpace(_map.Table) ? "gateway_access_stream" : _map.Table;

    private static string FormatDateTime(DateTimeOffset value)
        => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed class ArcRow
    {
        [JsonPropertyName("client_ip")]
        public string? ClientIp { get; set; }

        [JsonPropertyName("gateway_id")]
        public string? GatewayId { get; set; }

        [JsonPropertyName("is_attack")]
        public int IsAttack { get; set; }

        [JsonPropertyName("last_reason")]
        public string? LastReason { get; set; }

        [JsonPropertyName("sample_path")]
        public string? SamplePath { get; set; }

        [JsonPropertyName("req_count")]
        public double ReqCount { get; set; }
    }

    private sealed class SummaryRow
    {
        [JsonPropertyName("total")]
        public double Total { get; set; }

        [JsonPropertyName("blocked")]
        public double Blocked { get; set; }

        [JsonPropertyName("min_rate")]
        public double MinRate { get; set; }

        [JsonPropertyName("s2xx")]
        public double S2xx { get; set; }

        [JsonPropertyName("s3xx")]
        public double S3xx { get; set; }

        [JsonPropertyName("s4xx")]
        public double S4xx { get; set; }

        [JsonPropertyName("s5xx")]
        public double S5xx { get; set; }
    }

    private sealed class RouteRow
    {
        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("route_id")]
        public string? RouteId { get; set; }

        [JsonPropertyName("gateway_id")]
        public string? GatewayId { get; set; }

        [JsonPropertyName("req_count")]
        public double ReqCount { get; set; }

        [JsonPropertyName("blocked_count")]
        public double BlockedCount { get; set; }
    }
}
