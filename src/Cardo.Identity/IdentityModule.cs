using Cardo.Identity.Endpoints;
using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Identity.Security.WebAuthn;
using Cardo.Identity.Services;
using Cardo.Identity.Services.Grants;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Identity;

/// <summary>
/// 身份模块：OIDC 协议、会话、账户与身份管理服务。
/// IdP 宿主只做装配；控制面通过 OIDC/管理 API 交互，不直接访问身份表。
/// </summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentity(this IServiceCollection services)
    {
        // IdP 自有设置、审计与基础设施
        services.AddScoped<IdpSettingsStore>();
        services.AddScoped<IdpPanelClientService>();
        services.AddScoped<IdpAuditEventWriter>();
        services.AddScoped<IIdpInitializationState, IdpInitializationState>();
        services.AddSingleton<SmtpSecretProtector>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddOptions<DatabaseProbeOptions>();
        services.AddScoped<DatabaseProbe>();

        // 无状态工具与进程内存储
        services.AddSingleton<Argon2PasswordHasher>();
        services.AddSingleton<TotpAuthenticator>();
        services.AddSingleton<TotpSecretProtector>();
        services.AddSingleton<SigningKeyProtector>();
        services.AddSingleton<LogoutConfirmToken>();
        services.AddSingleton<SessionStore>();
        services.AddSingleton<PendingTotpStore>();
        services.AddSingleton<PasskeyCeremonyStore>();
        services.AddSingleton<AccountJarCookie>();
        services.AddSingleton<AuthorizationRequestCookie>();
        services.AddSingleton<PermissionSnapshotCache>();
        services.AddSingleton<ClientAuthCache>();

        // 会话与权限
        services.AddScoped<SessionAuthorizationService>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<SessionRotationService>();
        services.AddScoped<AccountSessionService>();
        services.AddScoped<SessionRevocationService>();
        services.AddScoped<SessionSecurityReconciler>();
        services.AddScoped<AccountSessionDirectory>();
        services.AddScoped<PermissionService>();
        services.AddScoped<ApprovalPeerService>();
        services.AddScoped<RoleService>();
        services.AddScoped<UserDetailBuilder>();
        services.AddScoped<UserQueryService>();
        services.AddScoped<MfaRequirementGuard>();
        services.AddScoped<MfaSessionGuard>();
        services.AddScoped<MfaImpactService>();
        services.AddScoped<SessionViewBuilder>();
        services.AddScoped<IdentityOverviewService>();
        services.AddScoped<IIdentityOverviewProvider, IdentityOverviewService>();

        // 账号、MFA 与注册
        services.AddScoped<UserService>();
        services.AddScoped<GroupService>();
        services.AddScoped<OneTimeTokenStore>();
        services.AddScoped<LoginService>();
        services.AddScoped<LoginMfaService>();
        services.AddScoped<LoginEnrollmentService>();
        services.AddScoped<LoginChallengeSupport>();
        services.AddScoped<LoginChallengeStore>();
        services.AddScoped<MfaAttemptService>();
        services.AddScoped<RecoveryCodeService>();
        services.AddScoped<AccountProfileService>();
        services.AddScoped<AccountPasswordService>();
        services.AddScoped<AccountAuthorizationService>();
        services.AddScoped<TotpService>();
        services.AddScoped<Fido2ServerFactory>();
        services.AddScoped<PasskeyAssertionVerifier>();
        services.AddScoped<PasskeyRegistrationService>();
        services.AddScoped<PasskeyService>();
        services.AddScoped<PasskeyMfaService>();
        services.AddScoped<StepUpService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<RegistrationService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<IdpSetupService>();
        services.AddScoped<ConsentInteractionService>();
        services.AddScoped<DeviceActivationService>();
        services.AddScoped<SettingsAdminService>();
        services.AddScoped<IAuthorizationHandler, SensitiveOperationAuthorizationHandler>();

        // OIDC 管理面与运行面
        services.AddOptions<TokenMappingOptions>();
        services.AddSingleton<ITokenMappingStore, RedisTokenMappingStore>();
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
        services.AddScoped<IResourceCatalog, ResourceCatalog>();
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
        services.AddScoped<SigningKeyService>();
        services.AddScoped<OidcIssuerAccessor>();
        services.AddScoped<OidcMetadataService>();
        services.AddScoped<OidcReadyFilter>();
        services.AddHostedService<OidcCorsRefresher>();
        services.AddHostedService<OidcCleanupService>();

        services.AddCors(options =>
        {
            options.AddPolicy(CardoDefaults.OidcCorsPolicy, policy =>
            {
                policy.SetIsOriginAllowed(OidcCorsOrigins.IsAllowed);
                policy.AllowAnyHeader();
                policy.WithMethods("GET", "POST", "OPTIONS");
                policy.WithExposedHeaders("WWW-Authenticate");
                policy.SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            });

            options.AddPolicy(CardoDefaults.AccountCorsPolicy, policy =>
            {
                policy.SetIsOriginAllowed(OidcCorsOrigins.IsAllowed);
                policy.WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS");
                policy.WithHeaders("Authorization", "Content-Type", "X-Requested-With");
                policy.WithExposedHeaders("WWW-Authenticate");
                policy.SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            });
        });

        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapDiscoveryEndpoints();
        app.MapJwksEndpoints();
        app.MapAuthorizeEndpoint();
        app.MapTokenEndpoint();
        app.MapIntrospectionEndpoint();
        app.MapUserInfoEndpoint();
        app.MapEndSessionEndpoint();
        app.MapRevocationEndpoint();
        app.MapDeviceAuthorizationEndpoint();
        app.MapSessionEndpoints();
        app.MapAccountSessionEndpoints();
        app.MapMfaEndpoints();
        app.MapPasskeyEndpoints();
        app.MapAccountProfileEndpoints();
        app.MapAccountSecurityEndpoints();
        app.MapAccountCredentialEndpoints();
        app.MapAccountAuthorizationEndpoints();
        app.MapConsentEndpoints();
        app.MapDeviceActivationEndpoints();
        app.MapRegistrationEndpoints();
        app.MapInvitationEndpoints();
        app.MapPublicEndpoints();
        app.MapInternalSetupEndpoints();
        app.MapInternalPanelClientEndpoints();
        app.MapInternalAuditEndpoints();
        app.MapInternalOverviewEndpoints();
        app.MapInternalApprovalPeersEndpoints();
        app.MapInternalResourceCatalogEndpoints();
        app.MapInternalTokenEndpoints();
        app.MapInternalAuthStateEndpoints();

        // 身份管理面
        app.MapUsersAdminEndpoints();
        app.MapUserSessionsAdminEndpoints();
        app.MapGroupsAdminEndpoints();
        app.MapRolesAdminEndpoints();
        app.MapClientsAdminEndpoints();
        app.MapResourcesAdminEndpoints();
        app.MapSigningKeysAdminEndpoints();
        app.MapSettingsAdminEndpoints();

        return app;
    }
}
