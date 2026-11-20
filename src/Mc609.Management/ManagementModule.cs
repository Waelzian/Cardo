using Mc609.Gateway;
using Mc609.IdP.Security;
using Mc609.IdP.Security.WebAuthn;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Management.Endpoints;
using Mc609.Management.Infrastructure;
using Mc609.Management.Services;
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

        // 无状态工具与进程内存储
        services.AddSingleton<Argon2PasswordHasher>();
        services.AddSingleton<TotpAuthenticator>();
        services.AddSingleton<TotpSecretProtector>();
        services.AddSingleton<SessionStore>();
        services.AddSingleton<LoginChallengeStore>();
        services.AddSingleton<PendingTotpStore>();
        services.AddSingleton<PasskeyCeremonyStore>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        // 请求级服务
        services.AddScoped<UserService>();
        services.AddScoped<GroupService>();
        services.AddScoped<OneTimeTokenStore>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<LoginService>();
        services.AddScoped<LoginMfaService>();
        services.AddScoped<AccountProfileService>();
        services.AddScoped<AccountPasswordService>();
        services.AddScoped<AccountAuthorizationService>();
        services.AddScoped<TotpService>();
        services.AddScoped<Fido2ServerFactory>();
        services.AddScoped<PasskeyService>();
        services.AddScoped<StepUpService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<RegistrationService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<UserViewBuilder>();
        services.AddScoped<PlatformSettingsStore>();
        services.AddScoped<AuditLogWriter>();
        services.AddScoped<DatabaseProbe>();
        services.AddScoped<GatewayResourceProtection>();

        return services;
    }

    public static IEndpointRouteBuilder MapManagement(this IEndpointRouteBuilder app)
    {
        app.MapSetupEndpoints();
        app.MapPublicEndpoints();
        app.MapAuthEndpoints();
        app.MapAccountSessionEndpoints();
        app.MapMfaEndpoints();
        app.MapPasskeyEndpoints();
        app.MapInvitationEndpoints();
        app.MapRegistrationEndpoints();
        app.MapAccountEndpoints();
        app.MapAccountProfileEndpoints();
        app.MapAccountAuthorizationEndpoints();
        app.MapUsersEndpoints();
        app.MapUserSessionsEndpoints();
        app.MapGroupsEndpoints();
        app.MapPlatformEndpoints();
        app.MapPlatformSecurityEndpoints();
        app.MapOidcSettingsEndpoints();
        app.MapClientsEndpoints();
        app.MapResourcesEndpoints();
        app.MapRolesEndpoints();
        app.MapSigningKeysEndpoints();
        app.MapConsentEndpoints();
        app.MapDeviceActivationEndpoints();
        app.MapGatewayApplicationsEndpoints();
        app.MapGatewayRoutesEndpoints();
        app.MapGatewayClustersEndpoints();
        app.MapGatewayConfigEndpoints();
        app.MapGatewayPublishEndpoints();

        return app;
    }
}
