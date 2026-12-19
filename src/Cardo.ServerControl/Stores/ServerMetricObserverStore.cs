using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Stores;

/// <summary>VictoriaMetrics 服务器遥测客户端（经 observe-gateway 读写）。</summary>
public sealed class ServerMetricObserverStore(
    IHttpClientFactory httpFactory,
    IOptionsMonitor<ServerTelemetryOptions> options,
    ILogger<ServerMetricObserverStore> logger)
{
    public const string HttpClientName = "server-telemetry-observer";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public bool IsConfigured
    {
        get
        {
            var obs = options.CurrentValue.Observer;
            return obs.Enabled && !string.IsNullOrWhiteSpace(obs.Url);
        }
    }

    public async Task InsertSamplesAsync(
        IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples,
        CancellationToken cancellationToken)
    {
        if (samples.Count == 0)
        {
            return;
        }

        var obs = options.CurrentValue.Observer;
        if (!obs.Enabled || string.IsNullOrWhiteSpace(obs.Url))
        {
            throw new InvalidOperationException("Observer 遥测通道未启用或未配置。");
        }

        var payload = samples.Select(x => new
        {
            server_id = x.ServerId.ToString("D"),
            sampled_at = x.Sample.SampledAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            cpu_percent = x.Sample.CpuPercent,
            memory_used_bytes = x.Sample.MemoryUsedBytes,
            memory_total_bytes = x.Sample.MemoryTotalBytes,
            memory_available_bytes = x.Sample.MemoryAvailableBytes,
            swap_used_bytes = x.Sample.SwapUsedBytes,
            load_1m = x.Sample.Load1m,
            load_5m = x.Sample.Load5m,
            load_15m = x.Sample.Load15m,
            net_rx_bytes_sec = x.Sample.NetRxBytesSec,
            net_tx_bytes_sec = x.Sample.NetTxBytesSec,
            net_rx_bytes_total = x.Sample.NetRxBytesTotal,
            net_tx_bytes_total = x.Sample.NetTxBytesTotal,
            networks = ServerMetricMapping.ParseNetworks(x.Sample.Networks)
                .ToDictionary(
                    kv => kv.Key,
                    kv => new { rx_bytes = kv.Value.RxBytes, tx_bytes = kv.Value.TxBytes },
                    StringComparer.Ordinal),
            disk_io_read_bytes = x.Sample.DiskIoReadBytes,
            disk_io_write_bytes = x.Sample.DiskIoWriteBytes,
            disks = ServerMetricMapping.ParseDisks(x.Sample.Disks).Select(disk => new
            {
                mount = disk.Mount,
                device = disk.Device,
                total_bytes = disk.TotalBytes,
                used_bytes = disk.UsedBytes,
            }).ToList(),
            disk_max_used_percent = x.Sample.DiskMaxUsedPercent,
            uptime_seconds = x.Sample.UptimeSeconds,
            process_count = x.Sample.ProcessCount,
        }).ToList();

        var url = obs.Url.TrimEnd('/') + "/ingest/servers/metrics";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"),
        };

        if (!string.IsNullOrWhiteSpace(obs.IngestToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", obs.IngestToken.Trim());
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1000, obs.InsertTimeoutMs)));

        var client = httpFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, timeout.Token);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            logger.LogWarning("Observer 写入服务器指标失败：status={Status} body={Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"Observer 写入失败：HTTP {(int)response.StatusCode}");
        }
    }

    public async Task<List<PromSeriesResult>> QueryRangeAsync(
        string promQl,
        DateTime fromUtc,
        DateTime toUtc,
        int stepSeconds,
        CancellationToken cancellationToken)
    {
        var obs = options.CurrentValue.Observer;
        var url = QueryHelpers.AddQueryString(
            obs.Url.TrimEnd('/') + "/query/metrics/api/v1/query_range",
            new Dictionary<string, string?>
            {
                ["query"] = promQl,
                ["start"] = new DateTimeOffset(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ["end"] = new DateTimeOffset(DateTime.SpecifyKind(toUtc, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ["step"] = Math.Clamp(stepSeconds, 5, 3600).ToString(CultureInfo.InvariantCulture) + "s",
            });

        return await ExecutePromQueryAsync(url, isMatrix: true, cancellationToken);
    }

    public async Task<List<PromSeriesResult>> QueryInstantAsync(
        string promQl,
        CancellationToken cancellationToken)
    {
        var obs = options.CurrentValue.Observer;
        var url = QueryHelpers.AddQueryString(
            obs.Url.TrimEnd('/') + "/query/metrics/api/v1/query",
            new Dictionary<string, string?>
            {
                ["query"] = promQl,
            });

        return await ExecutePromQueryAsync(url, isMatrix: false, cancellationToken);
    }

    private async Task<List<PromSeriesResult>> ExecutePromQueryAsync(
        string url,
        bool isMatrix,
        CancellationToken cancellationToken)
    {
        var obs = options.CurrentValue.Observer;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(obs.QueryToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", obs.QueryToken.Trim());
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, obs.QueryTimeoutMs)));

        var client = httpFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, timeout.Token);
        var body = await response.Content.ReadAsStringAsync(timeout.Token);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Observer 指标查询失败：status={Status} body={Body}", (int)response.StatusCode, body);
            throw new HttpRequestException($"Observer 查询失败：HTTP {(int)response.StatusCode}");
        }

        return ParsePromResponse(body, isMatrix);
    }

    private static List<PromSeriesResult> ParsePromResponse(string json, bool isMatrix)
    {
        var output = new List<PromSeriesResult>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Array)
        {
            return output;
        }

        foreach (var item in result.EnumerateArray())
        {
            var metric = new Dictionary<string, string>(StringComparer.Ordinal);
            if (item.TryGetProperty("metric", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in m.EnumerateObject())
                {
                    metric[prop.Name] = prop.Value.GetString() ?? string.Empty;
                }
            }

            var points = new List<(DateTime TimestampUtc, double Value)>();
            if (isMatrix)
            {
                if (item.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array)
                {
                    foreach (var pair in values.EnumerateArray())
                    {
                        if (TryReadPair(pair, out var pt))
                        {
                            points.Add(pt);
                        }
                    }
                }
            }
            else if (item.TryGetProperty("value", out var single) && TryReadPair(single, out var pt))
            {
                points.Add(pt);
            }

            output.Add(new PromSeriesResult(metric, points));
        }

        return output;
    }

    private static bool TryReadPair(JsonElement pair, out (DateTime TimestampUtc, double Value) point)
    {
        point = default;
        if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2)
        {
            return false;
        }

        if (!pair[0].TryGetDouble(out var tsSec))
        {
            return false;
        }

        double val = 0;
        if (pair[1].ValueKind == JsonValueKind.String)
        {
            if (!double.TryParse(pair[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            {
                return false;
            }
        }
        else if (!pair[1].TryGetDouble(out val))
        {
            return false;
        }

        var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(tsSec * 1000)).UtcDateTime;
        point = (dt, val);
        return true;
    }
}

public sealed record PromSeriesResult(
    Dictionary<string, string> Metric,
    List<(DateTime TimestampUtc, double Value)> Points);
