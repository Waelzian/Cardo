using System.Security.Cryptography;
using System.Text;
using Cardo.Observability.Alerts;
using Cardo.Observability.Contracts;
using Cardo.Observability.GatewayLogs;
using Cardo.Observability.GatewayMetrics;
using Cardo.Observability.Infrastructure;
using Cardo.Observability.Observability;
using Cardo.Platform.Observability;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Observability;

/// <summary>安全审计与观测：联邦查询、控制面指标、网关 rollup、平台告警。</summary>
public static class ObservabilityEndpoints
{
    public static void MapObservabilityApiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/observability")
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformRead));

        group.MapGet("/overview", GetOverviewAsync);
        group.MapGet("/gateways", GetGatewaysAsync);
        group.MapGet("/gateways/{deploymentId:guid}/series", GetSeriesAsync);
        group.MapGet("/gateways/{deploymentId:guid}/metrics", GetGatewayMetricsAsync);
        group.MapGet("/gateways/{deploymentId:guid}/live", StreamGatewayLiveAsync);
        group.MapGet("/alerts", ListAlertsAsync);
        group.MapPost("/gateways/collect", CollectAsync);
        group.MapPost("/alerts/evaluate", EvaluateAsync);

        // Prometheus 抓取入口：默认匿名；配置 Observability:Metrics:ScrapeToken 后要求 Bearer 口令。
        app.MapGet("/metrics", GetMetricsAsync);
    }

    private static IResult GetMetricsAsync(
        CardoMetrics metrics,
        IOptions<GatewayMetricsOptions> options,
        HttpContext context)
    {
        var expected = options.Value.ScrapeToken?.Trim() ?? string.Empty;

        if (expected.Length > 0)
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            var presented = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authorization[7..].Trim()
                : string.Empty;

            if (!FixedTimeEquals(presented, expected))
            {
                return Results.Unauthorized();
            }
        }

        return Results.Text(metrics.Render(), "text/plain; version=0.0.4; charset=utf-8");
    }

    private static bool FixedTimeEquals(string presented, string expected)
        => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(presented),
            Encoding.UTF8.GetBytes(expected));

    private static async Task<IResult> GetOverviewAsync(
        ObservabilityQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetOverviewAsync(cancellationToken));

    private static async Task<IResult> GetGatewaysAsync(
        ObservabilityQueryService service,
        CancellationToken cancellationToken)
    {
        var overview = await service.GetOverviewAsync(cancellationToken);
        return Results.Ok(new { items = overview.Gateways });
    }

    private static async Task<IResult> GetSeriesAsync(
        Guid deploymentId,
        int? hours,
        Guid? instanceId,
        ObservabilityQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetSeriesAsync(
            deploymentId,
            hours ?? 24,
            instanceId,
            cancellationToken));

    private static async Task<IResult> GetGatewayMetricsAsync(
        Guid deploymentId,
        string? window,
        Guid? instanceId,
        string? route,
        GatewayMetricsQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetDetailedMetricsAsync(
            deploymentId,
            window,
            instanceId,
            route,
            cancellationToken));

    private static async Task StreamGatewayLiveAsync(
        Guid deploymentId,
        HttpContext context,
        GatewayLiveWatchHub hub,
        CancellationToken cancellationToken)
    {
        using var subscription = hub.Subscribe(deploymentId);
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers["X-Accel-Buffering"] = "no";
        await context.Response.Body.FlushAsync(cancellationToken);

        var jsonOptions = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        try
        {
            await foreach (var frame in subscription.Reader.ReadAllAsync(cancellationToken))
            {
                var payload = System.Text.Json.JsonSerializer.Serialize(frame, jsonOptions);
                await context.Response.WriteAsync($"event: frame\ndata: {payload}\n\n", cancellationToken);
                await context.Response.Body.FlushAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 客户端断开。
        }
        catch (IOException)
        {
            // 写入途中断开。
        }
    }

    private static async Task<IResult> ListAlertsAsync(
        string? state,
        string? kind,
        string? severity,
        string? source,
        int? page,
        int? pageSize,
        PlatformAlertStore store,
        CancellationToken cancellationToken)
        => Results.Ok(await store.ListAsync(
            state,
            kind,
            severity,
            source,
            page ?? 1,
            pageSize ?? 25,
            cancellationToken));

    private static async Task<IResult> CollectAsync(
        GatewayMetricCollector collector,
        CancellationToken cancellationToken)
    {
        var collected = await collector.CollectOnceAsync(cancellationToken);
        return Results.Ok(new { collected });
    }

    private static async Task<IResult> EvaluateAsync(
        PlatformAlertEvaluator evaluator,
        CancellationToken cancellationToken)
    {
        await evaluator.EvaluateOnceAsync(cancellationToken);
        return Results.Ok(new { evaluated = true });
    }
}
