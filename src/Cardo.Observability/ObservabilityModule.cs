using Cardo.Observability.Alerts;
using Cardo.Observability.GatewayLogs;
using Cardo.Observability.GatewayMetrics;
using Cardo.Observability.Infrastructure;
using Cardo.Observability.NetworkTraffic;
using Cardo.Observability.Observability;
using Cardo.Observability.RealtimeMap;
using Cardo.Observability.RealtimeMap.Geo;
using Cardo.Observability.RealtimeMap.Traffic;
using Cardo.Observability.SecurityAudit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Observability;

/// <summary>
/// 审计与可观测模块：联邦审计三源、Observer 日志查询、网关指标 rollup、平台告警与控制面 /metrics。
/// 身份审计源由 Host 注入（IIdentityAuditSource），模块本身不直连 IdP。
/// </summary>
public static class ObservabilityModule
{
    public static IServiceCollection AddObservability(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<SecurityAuditOptions>(
            configuration.GetSection(SecurityAuditOptions.SectionName));
        services.Configure<GatewayLogStoreOptions>(
            configuration.GetSection(GatewayLogStoreOptions.SectionName));
        services.Configure<GatewayMetricsOptions>(
            configuration.GetSection(GatewayMetricsOptions.SectionName));
        services.Configure<PlatformAlertOptions>(
            configuration.GetSection(PlatformAlertOptions.SectionName));
        services.Configure<RealtimeMapOptions>(
            configuration.GetSection(RealtimeMapOptions.SectionName));

        services.AddScoped<OperationsAuditAdapter>();
        services.AddScoped<SecurityAuditService>();
        services.AddHttpClient<ObserverGatewayLogStore>(
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<IGatewayLogStore, ObserverGatewayLogStore>();
        services.AddHttpClient("observability-gateway-metrics");
        services.AddHttpClient("observability-alert-webhook");

        services.AddSingleton<GatewayMetricRollupStore>();
        services.AddSingleton<GatewayMetricObserverWriter>();
        services.AddSingleton<GatewayLiveWatchHub>();
        services.AddSingleton<GatewayMetricCollector>();
        services.AddHostedService(sp => sp.GetRequiredService<GatewayMetricCollector>());

        services.AddSingleton<AgentOfflineReader>();
        services.AddSingleton<GatewayAuthAlertCandidates>();
        services.AddSingleton<PlatformAlertCandidateCollector>();
        services.AddScoped<PlatformAlertNotifier>();
        services.AddScoped<PlatformAlertStore>();
        services.AddScoped<ObservabilityQueryService>();
        services.AddScoped<GatewayMetricsQueryService>();
        services.AddSingleton<PlatformAlertEvaluator>();
        services.AddHostedService(sp => sp.GetRequiredService<PlatformAlertEvaluator>());

        services.AddHttpClient(
            RealtimeTrafficStore.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient(
            ObserverStreamEndpoints.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient(
            ObserverMetricsClient.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddSingleton<ObserverMetricsClient>();
        services.AddSingleton<NetworkTrafficQueryService>();
        services.AddSingleton<GeoIpResolver>();
        services.AddHostedService<GeoIpWarmupService>();
        services.AddSingleton<RealtimeTrafficStore>();
        services.AddSingleton<GatewayNodeCache>();
        services.AddSingleton<RealtimeTrafficHub>();

        return services;
    }

    public static IEndpointRouteBuilder MapObservabilityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapSecurityAuditEndpoints();
        app.MapObservabilityApiEndpoints();
        app.MapObserverStreamEndpoints();
        app.MapNetworkTrafficEndpoints();
        app.MapRealtimeMapEndpoints();
        app.MapVmAlertWebhookEndpoints();
        return app;
    }
}
