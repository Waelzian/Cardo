using Cardo.ControlPanel.Endpoints;
using Cardo.ControlPanel.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.ControlPanel;

/// <summary>控制面板的编排层：聚合各业务模块，向界面输出统一管理 API。</summary>
public static class ControlPanelModule
{
    public static IServiceCollection AddControlPanel(this IServiceCollection services)
    {
        services.AddScoped<AuditQueryService>();
        services.AddScoped<PlatformSettingsService>();
        services.AddScoped<AlertChannelService>();
        services.AddScoped<GatewayExposeService>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<WorkspaceMemberService>();
        return services;
    }

    public static IEndpointRouteBuilder MapControlPanelEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapOverviewEndpoints();
        app.MapAuditEndpoints();
        app.MapControlSettingsEndpoints();
        app.MapAlertChannelEndpoints();
        app.MapGatewayExposeEndpoints();
        app.MapWorkspaceEndpoints();
        return app;
    }
}
