using Mc609.Gateway.Configuration;
using Mc609.Gateway.Runtime;
using Mc609.Gateway.Services;
using Mc609.Gateway.Stores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway;

public static class GatewayModule
{
    public static IServiceCollection AddGateway(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<GatewayRuntimeOptions>(
            configuration.GetSection(GatewayRuntimeOptions.SectionName));

        services.AddReverseProxy();

        // 运行面单例
        services.AddSingleton<GatewayConfigProvider>();
        services.AddSingleton<IProxyConfigProvider>(
            provider => provider.GetRequiredService<GatewayConfigProvider>());
        services.AddSingleton<GatewayPolicyRegistry>();
        services.AddSingleton<GatewayConfigurationStatus>();
        services.AddSingleton<GatewayConfigChangeListener>();
        services.AddSingleton<IConfigChangeListener>(
            provider => provider.GetRequiredService<GatewayConfigChangeListener>());
        services.AddSingleton<GatewaySnapshotStore>();
        services.AddSingleton<GatewayPublishedPointerStore>();
        services.AddSingleton<GatewayRuntimeReloader>();
        services.AddHostedService<GatewaySnapshotPollingService>();
        services.AddSingleton<MatcherPolicy, GatewayPortMatcherPolicy>();

        // 管理面
        services.AddScoped<GatewayConfigValidator>();
        services.AddScoped<GatewayConfigCompiler>();
        services.AddScoped<GatewayConfigPublisher>();
        services.AddScoped<GatewayConfigWriter>();
        services.AddScoped<GatewayReferenceService>();
        services.AddScoped<GatewayApplicationService>();
        services.AddScoped<GatewayRouteService>();
        services.AddScoped<GatewayClusterService>();
        services.AddScoped<GatewayConfigApplyService>();
        services.AddScoped<GatewayChangesetService>();
        services.AddScoped<GatewayPublishService>();
        services.AddHostedService<GatewayBaselineSeeder>();

        return services;
    }

    /// <summary>
    /// 网关代理端点。端口守卫的元数据与策略端点约定在这里附加；
    /// 保护中间件位于代理管线最前面，先于负载均衡与转发。
    /// </summary>
    public static IEndpointRouteBuilder MapGateway(this IEndpointRouteBuilder app)
    {
        var registry = app.ServiceProvider.GetRequiredService<GatewayPolicyRegistry>();
        var logger = app.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Mc609.Gateway.Endpoints");

        app.MapReverseProxy(pipeline =>
            {
                pipeline.UseMiddleware<GatewayProtectionMiddleware>();
                pipeline.UseLoadBalancing();
            })
            .ConfigureEndpoints((builder, route, _) =>
                GatewayPolicyEndpointConvention.Apply(builder, route, registry, logger));

        return app;
    }
}
