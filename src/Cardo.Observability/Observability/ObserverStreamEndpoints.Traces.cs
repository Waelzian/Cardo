using System.Globalization;
using Cardo.Observability.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Observability;

public static partial class ObserverStreamEndpoints
{
    private static async Task<IResult> GetTraceByIdAsync(
        string traceId,
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        if (!ObserverStreamQueryBuilder.IsValidTraceId(traceId))
        {
            return Results.BadRequest(new { code = "invalid_trace_id", message = "无效的 Trace ID 格式。" });
        }

        var opts = options.Value;
        var url = opts.Url.TrimEnd('/') + "/query/traces/api/traces/" + Uri.EscapeDataString(traceId.Trim());
        return await ProxyJsonAsync(httpFactory, url, opts, cancellationToken);
    }

    private static async Task<IResult> GetTraceServicesAsync(
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var url = opts.Url.TrimEnd('/') + "/query/traces/api/services";
        return await ProxyJsonAsync(httpFactory, url, opts, cancellationToken);
    }

    private static async Task<IResult> ListTracesAsync(
        string? service,
        string? operation,
        int? minDurationMs,
        bool? errorOnly,
        int? limit,
        string? lookback,
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var svc = (service ?? string.Empty).Trim();
        var op = (operation ?? string.Empty).Trim();
        var take = Math.Clamp(limit ?? 25, 1, 100);
        var window = ParseLookback(lookback);
        var endUs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L;
        var startUs = DateTimeOffset.UtcNow.Subtract(window).ToUnixTimeMilliseconds() * 1000L;

        var query = new Dictionary<string, string?>
        {
            ["limit"] = take.ToString(CultureInfo.InvariantCulture),
            ["start"] = startUs.ToString(CultureInfo.InvariantCulture),
            ["end"] = endUs.ToString(CultureInfo.InvariantCulture),
        };
        if (svc.Length > 0)
        {
            query["service"] = svc;
        }
        if (op.Length > 0)
        {
            query["operation"] = op;
        }
        if (minDurationMs is > 0)
        {
            query["minDuration"] = $"{Math.Clamp(minDurationMs.Value, 1, 300_000)}ms";
        }
        if (errorOnly == true)
        {
            query["tags"] = "{\"error\":\"true\"}";
        }

        var url = QueryHelpers.AddQueryString(opts.Url.TrimEnd('/') + "/query/traces/api/traces", query);
        return await ProxyJsonAsync(httpFactory, url, opts, cancellationToken);
    }

    private static async Task<IResult> ProxyJsonAsync(
        IHttpClientFactory httpFactory,
        string url,
        GatewayLogStoreOptions opts,
        CancellationToken cancellationToken)
    {
        var client = httpFactory.CreateClient(HttpClientName);
        using var req = CreateRequest(HttpMethod.Get, url, opts.BearerToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1000, opts.QueryTimeoutMs)));

        try
        {
            using var resp = await client.SendAsync(req, timeout.Token);
            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return Results.Json(
                    new { code = "observer_unavailable", message = "观测链路查询失败。", data = Array.Empty<object>(), error = $"upstream_{(int)resp.StatusCode}" },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Content(body, "application/json; charset=utf-8");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.Json(
                new { code = "observer_unavailable", message = "观测链路查询超时。", data = Array.Empty<object>(), error = "timeout" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (HttpRequestException)
        {
            return Results.Json(
                new { code = "observer_unavailable", message = "观测链路存储暂不可用。", data = Array.Empty<object>(), error = "unreachable" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static TimeSpan ParseLookback(string? raw) => (raw ?? "1h").Trim().ToLowerInvariant() switch
    {
        "15m" => TimeSpan.FromMinutes(15),
        "6h" => TimeSpan.FromHours(6),
        "24h" => TimeSpan.FromHours(24),
        _ => TimeSpan.FromHours(1),
    };
}
