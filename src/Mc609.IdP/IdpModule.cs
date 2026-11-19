using Mc609.IdP.Endpoints;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Services.Grants;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Mc609.IdP;

/// <summary>IdP 的服务与协议端点装配。Host 直接调用，Management 只消费 IdP 服务。</summary>
public static class IdpModule
{
    public static IServiceCollection AddIdp(this IServiceCollection services)
    {
        // 角色与权限
        services.AddScoped<RoleService>();
        services.AddScoped<PermissionService>();
        services.AddScoped<UserDetailBuilder>();
        services.AddScoped<UserQueryService>();
        services.AddScoped<MfaRequirementGuard>();
        services.AddScoped<SessionRotationService>();
        services.AddScoped<AccountSessionService>();
        services.AddScoped<AccountSessionDirectory>();
        services.AddSingleton<AccountJarCookie>();
        services.AddSingleton<AuthorizationRequestCookie>();

        // OIDC 管理面与运行面
        services.AddSingleton<TokenRevocationStore>();
        services.AddSingleton<IInternalTokenCache, InMemoryInternalTokenCache>();
        services.AddSingleton<IRevocationSet, DatabaseRevocationSet>();
        services.AddScoped<InternalTokenIssuer>();
        services.AddScoped<InternalTokenService>();
        services.AddScoped<IOpaqueTokenExchange, OpaqueTokenExchange>();
        services.AddSingleton<AuthorizationRequestStore>();
        services.AddSingleton<AuthorizationCodeStore>();
        services.AddSingleton<AccessTokenStore>();
        services.AddSingleton<RefreshTokenStore>();
        services.AddSingleton<DeviceCodeStore>();
        services.AddScoped<ClientStore>();
        services.AddScoped<ClientAdminService>();
        services.AddScoped<ResourceAdminService>();
        services.AddScoped<ScopeAdminService>();
        services.AddScoped<SigningKeyAdminService>();

        // OIDC 协议
        services.AddScoped<ClientAuthenticator>();
        services.AddScoped<ConsentService>();
        services.AddScoped<AuthorizeRequestValidator>();
        services.AddScoped<AuthorizeService>();
        services.AddScoped<DeviceAuthorizationService>();
        services.AddScoped<TokenIssuer>();
        services.AddScoped<TokenGrantTransaction>();
        services.AddScoped<OidcGrantPolicy>();
        services.AddScoped<TokenEndpointService>();
        services.AddScoped<AuthorizationCodeGrantHandler>();
        services.AddScoped<RefreshTokenGrantHandler>();
        services.AddScoped<ClientCredentialsGrantHandler>();
        services.AddScoped<DeviceCodeGrantHandler>();

        // 签名与协议元数据
        services.AddSingleton<SigningKeyProtector>();
        services.AddSingleton<LogoutConfirmToken>();
        services.AddScoped<SigningKeyService>();
        services.AddScoped<OidcIssuerAccessor>();
        services.AddScoped<OidcMetadataService>();
        services.AddScoped<OidcReadyFilter>();
        services.AddHostedService<OidcCorsRefresher>();
        services.AddHostedService<OidcCleanupService>();

        services.AddCors(options =>
        {
            options.AddPolicy(Mc609Defaults.OidcCorsPolicy, policy =>
            {
                policy.SetIsOriginAllowed(OidcCorsOrigins.IsAllowed);
                policy.AllowAnyHeader();
                policy.WithMethods("GET", "POST", "OPTIONS");
                policy.WithExposedHeaders("WWW-Authenticate");
                policy.SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            });

            options.AddPolicy(Mc609Defaults.AccountCorsPolicy, policy =>
            {
                policy.SetIsOriginAllowed(OidcCorsOrigins.IsAllowed);
                policy.WithMethods("GET", "PUT", "OPTIONS");
                policy.WithHeaders("Authorization", "Content-Type");
                policy.WithExposedHeaders("WWW-Authenticate");
                policy.SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            });
        });

        return services;
    }

    public static IEndpointRouteBuilder MapIdpEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapDiscoveryEndpoints();
        app.MapJwksEndpoints();
        app.MapAuthorizeEndpoint();
        app.MapTokenEndpoint();
        app.MapUserInfoEndpoint();
        app.MapEndSessionEndpoint();
        app.MapRevocationEndpoint();
        app.MapDeviceAuthorizationEndpoint();

        return app;
    }
}
