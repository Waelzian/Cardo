using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;

namespace Cardo.Observability.RealtimeMap.Traffic;

public sealed partial class RealtimeTrafficStore
{
    private async Task<(
        IReadOnlyList<RealtimeTrafficRow> Rows,
        RealtimeTrafficTotals Totals,
        IReadOnlyList<RealtimeRouteRow> Routes)> QueryObserverAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var arcsTask = QueryObserverArcsAsync(from, to, cancellationToken);
        var totalsTask = QueryObserverTotalsAsync(from, to, cancellationToken);
        var routesTask = QueryObserverRoutesAsync(from, to, cancellationToken);

        await Task.WhenAll(arcsTask, totalsTask, routesTask);
        return (arcsTask.Result, totalsTask.Result, routesTask.Result);
    }

    private async Task<IReadOnlyList<RealtimeTrafficRow>> QueryObserverArcsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        const string q = "source:gateway_stream"
            + " | stats by (client_ip, gateway_id, status, reject_reason, request_path, sample_rate) count() req_count";
        var items = await QueryStatsAsync(q, from, to, cancellationToken);
        var grouped = new Dictionary<(string Ip, string Gw, bool Attack), (string? Reason, string? Path, double Count)>();

        foreach (var item in items)
        {
            var ip = GetMetric(item.Metric, "client_ip");
            if (string.IsNullOrWhiteSpace(ip))
            {
                continue;
            }

            var gw = GetMetric(item.Metric, "gateway_id");
            var status = ParseInt(GetMetric(item.Metric, "status"));
            var attack = status >= 400;
            var rate = ParseSampleRate(GetMetric(item.Metric, "sample_rate"));
            var weight = item.Count / Math.Max(rate, 0.0001);
            var reason = NullIfEmpty(GetMetric(item.Metric, "reject_reason"));
            var path = NullIfEmpty(GetMetric(item.Metric, "request_path"));

            var key = (ip, gw, attack);
            if (grouped.TryGetValue(key, out var existing))
            {
                grouped[key] = (
                    reason ?? existing.Reason,
                    path ?? existing.Path,
                    existing.Count + weight);
            }
            else
            {
                grouped[key] = (reason, path, weight);
            }
        }

        var limit = Math.Clamp(_map.TopArcs, 1, 500);
        return grouped
            .OrderByDescending(x => x.Key.Attack)
            .ThenByDescending(x => x.Value.Count)
            .Take(limit)
            .Select(x => new RealtimeTrafficRow(
                x.Key.Ip, x.Key.Gw, x.Key.Attack, x.Value.Reason, x.Value.Path, x.Value.Count))
            .ToList();
    }

    private async Task<RealtimeTrafficTotals> QueryObserverTotalsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        const string q = "source:gateway_stream | stats by (status, sample_rate) count() req_count";
        var items = await QueryStatsAsync(q, from, to, cancellationToken);
        if (items.Count == 0)
        {
            return RealtimeTrafficTotals.Empty;
        }

        double total = 0, blocked = 0, s2 = 0, s3 = 0, s4 = 0, s5 = 0;
        var minRate = 1.0;

        foreach (var item in items)
        {
            var status = ParseInt(GetMetric(item.Metric, "status"));
            var rate = ParseSampleRate(GetMetric(item.Metric, "sample_rate"));
            if (rate < minRate)
            {
                minRate = rate;
            }

            var weight = item.Count / Math.Max(rate, 0.0001);
            total += weight;
            if (status >= 400)
            {
                blocked += weight;
            }
            if (status is >= 200 and < 300) s2 += weight;
            else if (status is >= 300 and < 400) s3 += weight;
            else if (status is >= 400 and < 500) s4 += weight;
            else if (status >= 500) s5 += weight;
        }

        return new RealtimeTrafficTotals(total, blocked, minRate, s2, s3, s4, s5);
    }

    private async Task<IReadOnlyList<RealtimeRouteRow>> QueryObserverRoutesAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        const string q = "source:gateway_stream request_path:*"
            + " | stats by (request_path, route_id, gateway_id, status, sample_rate) count() req_count";
        var items = await QueryStatsAsync(q, from, to, cancellationToken);
        var grouped = new Dictionary<(string Path, string Gw), (string RouteId, double Total, double Blocked)>();

        foreach (var item in items)
        {
            var path = GetMetric(item.Metric, "request_path");
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var gw = GetMetric(item.Metric, "gateway_id");
            var routeId = GetMetric(item.Metric, "route_id");
            var status = ParseInt(GetMetric(item.Metric, "status"));
            var rate = ParseSampleRate(GetMetric(item.Metric, "sample_rate"));
            var weight = item.Count / Math.Max(rate, 0.0001);
            var blockedWeight = status >= 400 ? weight : 0;

            var key = (path, gw);
            if (grouped.TryGetValue(key, out var existing))
            {
                grouped[key] = (
                    string.IsNullOrEmpty(routeId) ? existing.RouteId : routeId,
                    existing.Total + weight,
                    existing.Blocked + blockedWeight);
            }
            else
            {
                grouped[key] = (routeId, weight, blockedWeight);
            }
        }

        return grouped
            .OrderByDescending(x => x.Value.Total)
            .Take(6)
            .Select(x => new RealtimeRouteRow(
                x.Key.Path, x.Value.RouteId, x.Key.Gw, x.Value.Total, x.Value.Blocked))
            .ToList();
    }

    private async Task<List<(Dictionary<string, string> Metric, double Count)>> QueryStatsAsync(
        string logsQl,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(
            _log.Url.TrimEnd('/') + "/query/logs/select/logsql/stats_query",
            new Dictionary<string, string?>
            {
                ["query"] = logsQl,
                ["start"] = from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                ["end"] = to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            });

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(_log.BearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _log.BearerToken.Trim());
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
                logger.LogWarning("实时流量 VictoriaLogs 查询失败：status={Status} body={Body}", (int)response.StatusCode, body);
                throw new BusinessErrorException(503, "realtime_map_unavailable", "实时流量存储查询失败。");
            }

            return ParseStatsVector(body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(503, "realtime_map_unavailable", "实时流量存储查询超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(503, "realtime_map_unavailable", "实时流量存储暂不可用。");
        }
        catch (System.Text.Json.JsonException)
        {
            throw new BusinessErrorException(503, "realtime_map_unavailable", "实时流量存储返回了无效响应。");
        }
    }

    private static List<(Dictionary<string, string> Metric, double Count)> ParseStatsVector(string json)
    {
        var list = new List<(Dictionary<string, string>, double)>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("VictoriaLogs stats_query 缺少 data.result。");
        }

        foreach (var entry in result.EnumerateArray())
        {
            var metric = new Dictionary<string, string>(StringComparer.Ordinal);
            if (entry.TryGetProperty("metric", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in m.EnumerateObject())
                {
                    metric[prop.Name] = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString() ?? string.Empty
                        : prop.Value.ToString();
                }
            }

            double val = 0;
            if (entry.TryGetProperty("value", out var v)
                && v.ValueKind == JsonValueKind.Array
                && v.GetArrayLength() >= 2)
            {
                var elem = v[1];
                if (elem.ValueKind == JsonValueKind.String)
                {
                    double.TryParse(elem.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out val);
                }
                else if (elem.ValueKind == JsonValueKind.Number)
                {
                    elem.TryGetDouble(out val);
                }
            }

            list.Add((metric, val));
        }

        return list;
    }

    private static string GetMetric(Dictionary<string, string> metric, string key)
        => metric.TryGetValue(key, out var val) ? val : string.Empty;

    private static int ParseInt(string raw)
        => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static double ParseSampleRate(string raw)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : 1.0;
}
