using Cardo.ControlPanel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.ControlPanel;

/// <summary>控制面板的编排层：聚合各业务模块，向界面输出统一管理 API。</summary>
public static class ControlPanelModule
{
    public static IServiceCollection AddControlPanel(this IServiceCollection services)
    {
        return services;
    }

    public static IEndpointRouteBuilder MapControlPanelEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapOverviewEndpoints();
        return app;
    }
}
