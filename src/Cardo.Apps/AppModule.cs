using Cardo.Apps.Endpoints;
using Cardo.Apps.Infrastructure;
using Cardo.Apps.Services;
using Cardo.ServerControl.Contracts;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Apps;

/// <summary>
/// 应用商店与部署引擎：包目录、放置、修订编译、生命周期操作、审批与结果回传。
/// Node/Agent 通道由 ServerControl 提供，本模块只实现 bridge 与节点删除保护。
/// </summary>
public static class AppModule
{
    public static IServiceCollection AddApps(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<AppStoreOptions>(configuration.GetSection(AppStoreOptions.SectionName));

        services.AddScoped<AppPackageValidator>();
        services.AddScoped<AppPackageSigningKeyService>();
        services.AddScoped<AppSecretProtector>();
        services.AddScoped<AppPackageVersionVerifier>();
        services.AddScoped<AppPackageService>();
        services.AddScoped<AppPackageSeeder>();
        services.AddScoped<ComposeImportService>();
        services.AddScoped<AppArtifactTokenService>();
        services.AddScoped<AppArtifactService>();

        services.AddScoped<AppPlacementService>();
        services.AddScoped<NodeSandboxPolicy>();
        services.AddScoped<AppDeploymentPlanner>();
        services.AddScoped<AppDeploymentStateService>();
        services.AddScoped<AppDeploymentDispatcher>();
        services.AddScoped<AppDeploymentResultService>();
        services.AddScoped<AppDeploymentService>();
        services.AddScoped<FreeformDeploymentService>();
        services.AddScoped<AppDeploymentOperationsService>();
        services.AddScoped<IAppGatewayDeploymentSource, AppGatewayDeploymentSource>();
        services.AddScoped<IAppDeploymentBridge, AppDeploymentBridge>();
        services.AddScoped<INodeDeletionGuard, AppNodeDeletionGuard>();

        services.AddHostedService<AppDeploymentPumpService>();
        return services;
    }

    public static IEndpointRouteBuilder MapAppEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAppPackageEndpoints();
        app.MapAppArtifactEndpoints();
        app.MapAppDeploymentEndpoints();
        app.MapAppFreeformEndpoints();
        return app;
    }
}
