using Cardo.Identity.Security;
using Cardo.Observability.SecurityAudit;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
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
        services.AddOptions<BffErrorMappingOptions>()
            .Bind(configuration.GetSection(BffErrorMappingOptions.SectionName));

        services.AddMemoryCache();
        services.AddSingleton<Argon2PasswordHasher>();
        services.AddSingleton<PanelTokenProtector>();
        services.AddSingleton<PanelOidcStateProtector>();
        services.AddSingleton<PanelClientRegistrationState>();
        services.AddSingleton<PanelRefreshGate>();

        services.AddScoped<PanelSessionStore>();
        services.AddScoped<PanelSessionService>();
        services.AddScoped<BreakGlassService>();
        services.AddScoped<ControlSetupService>();
        services.AddScoped<IIdentityOverviewProvider, IdpIdentityOverviewProvider>();
        services.AddScoped<IApprovalPeerDirectory, IdpApprovalPeerDirectory>();
        services.AddScoped<IResourceCatalog, IdpResourceCatalog>();
        services.AddScoped<IIdentityAuditSource, IdpAuditSource>();
        services.AddScoped<IAuthorizationHandler, PanelSensitiveOperationAuthorizationHandler>();

        // 会话校验不应被 IdP 的默认 HttpClient 超时拖住；超时由 SendAsync 转 503。
        services.AddHttpClient<PanelOidcClient>(client => client.Timeout = TimeSpan.FromSeconds(5));
        services.AddHttpClient<IdpProxyClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddHostedService<PanelSessionCleanupService>();
        services.AddHostedService<PanelClientRegistrationService>();

        return services;
    }
}
