using System.Globalization;
using System.Text.Json;
using Cardo.Observability.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Observability;

public static partial class ObserverStreamEndpoints
{
    private static async Task<IResult> GetLogsHistogramAsync(
        string? source,
        string? q,
        string? gatewayId,
        string? routeId,
        string? serverId,
        string? containerName,
        string? level,
        string? statusClass,
        string? clientIp,
        string? traceId,
        int? minutes,
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var winMinutes = Math.Clamp(minutes ?? 60, 1, 10_080);
        var stepSeconds = winMinutes <= 30 ? 60 : winMinutes <= 120 ? 120 : winMinutes <= 360 ? 300 : 1800;
        var to = DateTimeOffset.UtcNow;
        var from = to.AddMinutes(-winMinutes);
        var filter = new ObserverLogFilter(source, q, gatewayId, routeId, serverId, containerName, level, statusClass, clientIp, traceId);
        var logsQl = $"{ObserverStreamQueryBuilder.BuildLogsFilter(filter)} | stats count() hits";

        var url = QueryHelpers.AddQueryString(
            opts.Url.TrimEnd('/') + "/query/logs/select/logsql/stats_query_range",
            new Dictionary<string, string?>
            {
                ["query"] = logsQl,
                ["start"] = from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["end"] = to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["step"] = stepSeconds.ToString(CultureInfo.InvariantCulture) + "s",
            });

        var client = httpFactory.CreateClient(HttpClientName);
        using var req = CreateRequest(HttpMethod.Get, url, opts.BearerToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1000, opts.QueryTimeoutMs)));

        try
        {
            using var resp = await client.SendAsync(req, timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return Results.Ok(new { stepSeconds, buckets = Array.Empty<object>() });
            }

            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            using var doc = JsonDocument.Parse(body);
            var buckets = new List<object>();
            if (doc.RootElement.TryGetProperty("data", out var data)
                && data.TryGetProperty("result", out var result)
                && result.ValueKind == JsonValueKind.Array
                && result.GetArrayLength() > 0
                && result[0].TryGetProperty("values", out var values)
                && values.ValueKind == JsonValueKind.Array)
            {
                foreach (var pair in values.EnumerateArray())
                {
                    if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2) continue;
                    if (!pair[0].TryGetDouble(out var tsSec)) continue;
                    var count = 0d;
                    if (pair[1].ValueKind == JsonValueKind.String)
                        double.TryParse(pair[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out count);
                    else
                        pair[1].TryGetDouble(out count);
                    buckets.Add(new
                    {
                        timestamp = DateTimeOffset.FromUnixTimeSeconds((long)Math.Round(tsSec)),
                        count = Math.Max(0, (long)Math.Round(count)),
                    });
                }
            }

            return Results.Ok(new { stepSeconds, buckets });
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            return Results.Ok(new { stepSeconds, buckets = Array.Empty<object>() });
        }
    }
}
