using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Platform.Http;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Host.PanelAuth;

public static class PanelAuthModule
{
    public static IServiceCollection AddPanelAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PanelOptions>()
            .Bind(configuration.GetSection(PanelOptions.SectionName));
        services.AddOptions<IdpConnectionOptions>()
            .Bind(configuration.GetSection(IdpConnectionOptions.SectionName));

        services.AddMemoryCache();
        services.AddSingleton<Argon2PasswordHasher>();
        services.AddSingleton<PanelTokenProtector>();
        services.AddSingleton<PanelOidcStateProtector>();

        services.AddScoped<PanelSessionStore>();
        services.AddScoped<PanelSessionService>();
        services.AddScoped<BreakGlassService>();
        services.AddScoped<ControlSetupService>();
        services.AddScoped<IIdentityOverviewProvider, IdpIdentityOverviewProvider>();
        services.AddScoped<IResourceCatalog, IdpResourceCatalog>();
        services.AddScoped<IAuthorizationHandler, PanelSensitiveOperationAuthorizationHandler>();

        services.AddHttpClient<PanelOidcClient>();
        services.AddHttpClient<IdpProxyClient>();
        services.AddHostedService<PanelSessionCleanupService>();

        return services;
    }
}
