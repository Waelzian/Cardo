using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Endpoints;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl;

/// <summary>
/// 网关控制面：环境、部署、每部署业务模型、编译、发布、对账与漂移。
/// 配置与发布以部署为单位；APISIX/etcd 由外部预置，控制面板只经 Admin API 管理。
/// </summary>
public static class GatewayControlModule
{
    public static IServiceCollection AddGatewayControl(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options = configuration
            .GetSection(ApisixOptions.SectionName)
            .Get<ApisixOptions>()
            ?? new ApisixOptions();

        services.Configure<ApisixOptions>(configuration.GetSection(ApisixOptions.SectionName));
        services.Configure<IdentityEdgeOptions>(configuration.GetSection(IdentityEdgeOptions.SectionName));

        services.AddHttpClient<ApisixAdminClient>(client =>
        {
            client.Timeout = options.Timeout;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            // Admin URL 由 gateway.write 配置；不接受重定向，避免被指向非预期地址。
            AllowAutoRedirect = false,
        });

        services.AddSingleton<DeploymentCredentialProtector>();
        services.AddScoped<DeploymentCredentialStore>();
        services.AddSingleton<ClusterLeaseStore>();

        services.AddScoped<EnvironmentService>();
        services.AddScoped<DeploymentService>();
        services.AddScoped<CloneService>();
        services.AddScoped<ApplicationService>();
        services.AddScoped<RouteService>();
        services.AddScoped<ClusterService>();
        services.AddSingleton<Compilation.GatewayCompiler>();
        services.AddScoped<GatewayCompilationService>();
        services.AddScoped<ChangesetService>();

        services.AddScoped<ApisixObservedReader>();
        services.AddScoped<ApisixPrecheckService>();
        services.AddScoped<ReleaseService>();
        services.AddScoped<ReleaseApplier>();
        services.AddScoped<ReleaseVerification>();
        services.AddScoped<ReleaseCompensation>();
        services.AddScoped<ReleaseExecutor>();
        services.AddScoped<RoutePolicySwitcher>();
        services.AddScoped<DriftService>();
        services.AddScoped<ReconcileService>();
        services.AddScoped<Cardo.Shared.IGatewayOverviewProvider, GatewayOverviewService>();
        services.AddHostedService<Background.ReleaseQueueService>();
        services.AddHostedService<Background.DeploymentHealthService>();
        services.AddHostedService<Background.DriftPollingService>();

        services.AddScoped<RoutePolicyStore>();
        services.AddScoped<RoutePolicyService>();

        return services;
    }

    public static IEndpointRouteBuilder MapGatewayControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGatewayProbeEndpoints();
        app.MapRoutePolicyEndpoints();
        app.MapEnvironmentEndpoints();
        app.MapDeploymentEndpoints();
        app.MapApplicationEndpoints();
        app.MapRouteEndpoints();
        app.MapClusterEndpoints();
        app.MapChangesetEndpoints();
        app.MapReleaseEndpoints();
        app.MapDriftEndpoints();
        app.MapPluginCatalogEndpoints();
        app.MapResourceCatalogEndpoints();
        return app;
    }
}
