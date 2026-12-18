using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Observability.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.NetworkTraffic;

public sealed record PromVectorSample(
    IReadOnlyDictionary<string, string> Metric,
    double TimestampSeconds,
    double Value);

public sealed record PromMatrixSeries(
    IReadOnlyDictionary<string, string> Metric,
    IReadOnlyList<(DateTimeOffset Timestamp, double Value)> Points);

/// <summary>
/// 经 observe-gateway (/query/metrics/api/v1/*) 查询 VictoriaMetrics 的 PromQL 只读客户端。
/// </summary>
public sealed partial class ObserverMetricsClient(
    IHttpClientFactory httpFactory,
    IOptions<GatewayLogStoreOptions> options,
    ILogger<ObserverMetricsClient> logger)
{
    public const string HttpClientName = "observability-promql";

    private readonly GatewayLogStoreOptions _options = options.Value;

    public bool Enabled => _options.Enabled && !string.IsNullOrWhiteSpace(_options.Url);

    public async Task<IReadOnlyList<PromVectorSample>> QueryInstantAsync(
        string promQl,
        CancellationToken cancellationToken)
    {
        EnsureEnabled();
        var url = QueryHelpers.AddQueryString(
            _options.Url.TrimEnd('/') + "/query/metrics/api/v1/query",
            new Dictionary<string, string?> { ["query"] = promQl });

        var body = await SendAsync(url, cancellationToken);
        return ParseVector(body);
    }

    public async Task<IReadOnlyList<PromMatrixSeries>> QueryRangeAsync(
        string promQl,
        DateTimeOffset from,
        DateTimeOffset to,
        int stepSeconds,
        CancellationToken cancellationToken)
    {
        EnsureEnabled();
        var url = QueryHelpers.AddQueryString(
            _options.Url.TrimEnd('/') + "/query/metrics/api/v1/query_range",
            new Dictionary<string, string?>
            {
                ["query"] = promQl,
                ["start"] = from.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ["end"] = to.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
                ["step"] = Math.Clamp(stepSeconds, 5, 3600).ToString(CultureInfo.InvariantCulture) + "s",
            });

        var body = await SendAsync(url, cancellationToken);
        return ParseMatrix(body);
    }

    public static string SanitizeLabelValue(string? raw, int maxLen = 64)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLen)
        {
            trimmed = trimmed[..maxLen];
        }

        return SafeLabelRegex().IsMatch(trimmed) ? trimmed : string.Empty;
    }

    private void EnsureEnabled()
    {
        if (!Enabled)
        {
            throw BusinessErrorException.Conflict("metrics_store_disabled", "观测指标查询通道未启用。");
        }
    }

    private async Task<string> SendAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(_options.BearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.BearerToken.Trim());
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, _options.QueryTimeoutMs)));

        try
        {
            var client = httpFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("VictoriaMetrics PromQL 查询失败：status={Status}", (int)response.StatusCode);
                throw new BusinessErrorException(503, "observer_unavailable", "网络流量指标存储查询失败。");
            }

            return body;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(503, "observer_unavailable", "网络流量指标存储查询超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(503, "observer_unavailable", "网络流量指标存储暂不可用。");
        }
    }

    private static List<PromVectorSample> ParseVector(string json)
    {
        var result = new List<PromVectorSample>();
        using var doc = JsonDocument.Parse(json);
        if (!TryGetResultArray(doc.RootElement, out var array))
        {
            return result;
        }

        foreach (var entry in array.EnumerateArray())
        {
            var metric = ReadMetricLabels(entry);
            if (entry.TryGetProperty("value", out var pair) && TryReadPair(pair, out var ts, out var val))
            {
                result.Add(new PromVectorSample(metric, ts, val));
            }
        }

        return result;
    }

    private static List<PromMatrixSeries> ParseMatrix(string json)
    {
        var result = new List<PromMatrixSeries>();
        using var doc = JsonDocument.Parse(json);
        if (!TryGetResultArray(doc.RootElement, out var array))
        {
            return result;
        }

        foreach (var entry in array.EnumerateArray())
        {
            var metric = ReadMetricLabels(entry);
            var points = new List<(DateTimeOffset, double)>();
            if (entry.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array)
            {
                foreach (var pair in values.EnumerateArray())
                {
                    if (TryReadPair(pair, out var ts, out var val))
                    {
                        var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(ts * 1000));
                        points.Add((dt, val));
                    }
                }
            }

            result.Add(new PromMatrixSeries(metric, points));
        }

        return result;
    }

    private static bool TryGetResultArray(JsonElement root, out JsonElement array)
    {
        array = default;
        return root.TryGetProperty("data", out var data)
            && data.TryGetProperty("result", out array)
            && array.ValueKind == JsonValueKind.Array;
    }

    private static Dictionary<string, string> ReadMetricLabels(JsonElement entry)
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

        return metric;
    }

    private static bool TryReadPair(JsonElement pair, out double timestampSeconds, out double value)
    {
        timestampSeconds = 0;
        value = 0;
        if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2)
        {
            return false;
        }

        if (!pair[0].TryGetDouble(out timestampSeconds))
        {
            return false;
        }

        if (pair[1].ValueKind == JsonValueKind.String)
        {
            return double.TryParse(pair[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        return pair[1].TryGetDouble(out value) && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    [GeneratedRegex("^[A-Za-z0-9._:/-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeLabelRegex();
}
