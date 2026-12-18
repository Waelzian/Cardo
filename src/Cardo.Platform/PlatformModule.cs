using Cardo.Platform.Email;
using Cardo.Platform.Notifications;
using Cardo.Platform.Observability;
using Cardo.Platform.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Platform;

/// <summary>平台基础能力：设置、审计、邮件、多渠道通知。由 Host 装配，供各业务模块消费。</summary>
public static class PlatformModule
{
    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddScoped<EnvironmentContext>();
        services.AddScoped<Cardo.Shared.IEnvironmentContext>(sp => sp.GetRequiredService<EnvironmentContext>());
        services.AddScoped<PlatformSettingsStore>();
        services.AddScoped<IInitializationState, InitializationState>();
        services.AddScoped<AuditEventWriter>();
        services.AddSingleton<AgentCaPemCache>();
        services.AddScoped<AgentCaService>();
        services.AddScoped<DatabaseProbe>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<SmtpSecretProtector>();
        services.AddSingleton<AlertChannelSecretProtector>();
        services.AddScoped<AlertChannelDispatcher>();
        services.AddHttpClient(AlertChannelDispatcher.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
            });
        services.AddSingleton<CardoMetrics>();

        return services;
    }
}
