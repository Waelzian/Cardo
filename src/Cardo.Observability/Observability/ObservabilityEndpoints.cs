using Cardo.Observability.Alerts;
using Cardo.Observability.Contracts;
using Cardo.Observability.GatewayLogs;
using Cardo.Observability.GatewayMetrics;
using Cardo.Observability.Observability;
using Cardo.Platform.Observability;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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
        group.MapGet("/alerts", ListAlertsAsync);
        group.MapPost("/gateways/collect", CollectAsync);
        group.MapPost("/alerts/evaluate", EvaluateAsync);

        // Prometheus 抓取入口：低基数、无鉴权；Host 默认只监听回环/内网。
        app.MapGet("/metrics", (CardoMetrics metrics) => Results.Text(
            metrics.Render(),
            "text/plain; version=0.0.4; charset=utf-8"));
    }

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
        ObservabilityQueryService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetSeriesAsync(
            deploymentId,
            hours ?? 24,
            cancellationToken));

    private static async Task<IResult> ListAlertsAsync(
        string? state,
        string? kind,
        string? severity,
        int? page,
        int? pageSize,
        PlatformAlertStore store,
        CancellationToken cancellationToken)
        => Results.Ok(await store.ListAsync(
            state,
            kind,
            severity,
            page ?? 1,
            pageSize ?? 25,
            cancellationToken));

    private static async Task<IResult> CollectAsync(
        GatewayMetricCollector collector,
        CancellationToken cancellationToken)
    {
        await collector.CollectOnceAsync(cancellationToken);
        return Results.Ok(new { collected = true });
    }

    private static async Task<IResult> EvaluateAsync(
        PlatformAlertEvaluator evaluator,
        CancellationToken cancellationToken)
    {
        await evaluator.EvaluateOnceAsync(cancellationToken);
        return Results.Ok(new { evaluated = true });
    }
}
