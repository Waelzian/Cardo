using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.Management.Endpoints;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Platform.Email;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Mc609.Management;

public static class ManagementModule
{
    public static IServiceCollection AddManagement(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddSingleton<Argon2PasswordHasher>();
        services.AddScoped<UserService>();
        services.AddScoped<PlatformSettingsStore>();
        services.AddScoped<AuditLogWriter>();
        services.AddScoped<DatabaseProbe>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        return services;
    }

    public static IEndpointRouteBuilder MapManagement(this IEndpointRouteBuilder app)
    {
        app.MapSetupEndpoints();
        app.MapAuthEndpoints();
        app.MapPlatformEndpoints();

        return app;
    }
}
