using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl;

/// <summary>
/// 网关控制面：把业务模型编译为 APISIX 资源，并通过 Admin API 发布与对账。
/// M0 只提供 Admin API 连通性探测，业务模型与发布在 M2 实现。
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

        services.AddHttpClient<ApisixAdminClient>(client =>
        {
            client.Timeout = options.Timeout;
        });

        services.AddScoped<Stores.RoutePolicyStore>();
        services.AddScoped<Services.RoutePolicyService>();

        return services;
    }

    public static IEndpointRouteBuilder MapGatewayControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGatewayProbeEndpoints();
        app.MapRoutePolicyEndpoints();
        return app;
    }
}
