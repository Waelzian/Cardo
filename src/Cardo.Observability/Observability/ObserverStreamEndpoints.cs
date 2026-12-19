using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Observability.Infrastructure;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Observability;

/// <summary>实时日志尾流 (VictoriaLogs tail) 与链路追踪 (VictoriaTraces Jaeger API) 流式代理。</summary>
public static partial class ObserverStreamEndpoints
{
    public const string HttpClientName = "observability-stream";

    public static void MapObserverStreamEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/observability")
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformRead));

        group.MapGet("/logs/query", QueryLogsAsync);
        group.MapGet("/logs/tail", TailLogsAsync);
        group.MapGet("/logs/histogram", GetLogsHistogramAsync);
        group.MapGet("/traces/services", GetTraceServicesAsync);
        group.MapGet("/traces/{traceId}", GetTraceByIdAsync);
        group.MapGet("/traces", ListTracesAsync);
    }

    private static async Task<IResult> QueryLogsAsync(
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
        int? limit,
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var winMinutes = Math.Clamp(minutes ?? 60, 1, 10_080);
        var take = Math.Clamp(limit ?? 150, 1, 500);
        var filter = new ObserverLogFilter(source, q, gatewayId, routeId, serverId, containerName, level, statusClass, clientIp, traceId);
        var logsQl = $"{ObserverStreamQueryBuilder.BuildLogsFilter(filter)} _time:{winMinutes}m | sort by (_time desc) | limit {take}";

        var url = QueryHelpers.AddQueryString(
            opts.Url.TrimEnd('/') + "/query/logs/select/logsql/query",
            new Dictionary<string, string?> { ["query"] = logsQl });

        var client = httpFactory.CreateClient(HttpClientName);
        using var req = CreateRequest(HttpMethod.Get, url, opts.BearerToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1000, opts.QueryTimeoutMs)));

        try
        {
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                var error = $"upstream_{(int)resp.StatusCode}";
                return Results.Json(
                    new { code = "observer_unavailable", message = "观测日志查询失败。", items = Array.Empty<object>(), error },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(timeout.Token);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var items = new List<JsonElement>(Math.Min(take, 256));
            while (items.Count < take && await reader.ReadLineAsync(timeout.Token) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    using var doc = JsonDocument.Parse(line);
                    items.Add(doc.RootElement.Clone());
                }
                catch (JsonException)
                {
                    // 单行非法不阻断整个实时查询。
                }
            }

            return Results.Ok(new { items });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Results.Json(
                new { code = "observer_unavailable", message = "观测日志查询超时。", items = Array.Empty<object>(), error = "timeout" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (HttpRequestException)
        {
            return Results.Json(
                new { code = "observer_unavailable", message = "观测日志存储暂不可用。", items = Array.Empty<object>(), error = "unreachable" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static async Task TailLogsAsync(
        HttpContext context,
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
        IHttpClientFactory httpFactory,
        IOptions<GatewayLogStoreOptions> options,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var filter = new ObserverLogFilter(source, q, gatewayId, routeId, serverId, containerName, level, statusClass, clientIp, traceId);
        var logsQl = ObserverStreamQueryBuilder.BuildLogsFilter(filter);
        var url = QueryHelpers.AddQueryString(
            opts.Url.TrimEnd('/') + "/query/logs/select/logsql/tail",
            new Dictionary<string, string?> { ["query"] = logsQl });

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        await context.Response.Body.FlushAsync(cancellationToken);

        var client = httpFactory.CreateClient(HttpClientName);
        using var req = CreateRequest(HttpMethod.Get, url, opts.BearerToken);

        try
        {
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                await context.Response.WriteAsync(
                    $"event: error\ndata: {{\"code\":\"upstream_unavailable\",\"status\":{(int)resp.StatusCode}}}\n\n",
                    cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
                return;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!cancellationToken.IsCancellationRequested
                   && await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                await context.Response.WriteAsync($"event: log\ndata: {line}\n\n", cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 客户端关闭连接。
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            if (context.RequestAborted.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await context.Response.WriteAsync(
                    "event: error\ndata: {\"code\":\"upstream_unavailable\",\"message\":\"观测日志流不可用\"}\n\n",
                    CancellationToken.None);
                await context.Response.Body.FlushAsync(CancellationToken.None);
            }
            catch (IOException)
            {
                // 客户端已断开。
            }
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string bearerToken)
    {
        var req = new HttpRequestMessage(method, url);
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken.Trim());
        }
        return req;
    }
}
