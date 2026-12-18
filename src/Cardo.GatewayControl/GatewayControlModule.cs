using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Endpoints;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl;

/// <summary>
/// 网关控制面：部署、每部署业务模型、编译、发布、对账与漂移。
/// 配置与发布以部署为单位；APISIX/etcd 由外部预置，控制面板只经 Admin API 管理。
/// </summary>
public static class GatewayControlModule
{
    public static IServiceCollection AddGatewayControl(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ApisixOptions>(configuration.GetSection(ApisixOptions.SectionName));
        services.AddOptions<CardoAuthOptions>()
            .Bind(configuration.GetSection(CardoAuthOptions.SectionName))
            .Validate(
                options => string.IsNullOrWhiteSpace(options.ResolveUrl)
                           || CardoUrl.IsAbsoluteHttpUrl(options.ResolveUrl),
                "Gateway:CardoAuth:ResolveUrl 必须是绝对 http/https URL。")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.ResolveUrl)
                           || !string.IsNullOrWhiteSpace(options.ServiceToken),
                "Gateway:CardoAuth:ResolveUrl 配置后必须配置 Gateway:CardoAuth:ServiceToken。")
            .Validate(
                options => string.IsNullOrWhiteSpace(options.ServiceToken)
                           || string.Equals(
                               options.ServiceToken,
                               configuration["Idp:InternalApiToken"],
                               StringComparison.Ordinal),
                "Gateway:CardoAuth:ServiceToken 必须与 Idp:InternalApiToken 一致。")
            .ValidateOnStart();
        services.Configure<GatewayLogOptions>(configuration.GetSection(GatewayLogOptions.SectionName));
        services.Configure<PluginPackageOptions>(configuration.GetSection(PluginPackageOptions.SectionName));
        services.Configure<Contracts.GatewayAgentOptions>(configuration.GetSection(Contracts.GatewayAgentOptions.SectionName));

        // HttpClient 自身不设超时；每次请求按 IOptionsMonitor 的当前值建链式 CTS，配置热更新生效。
        services.AddHttpClient<ApisixAdminClient>(client =>
        {
            client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            // Admin URL 由 gateway.write 配置；不接受重定向，避免被指向非预期地址。
            AllowAutoRedirect = false,
        });

        services.AddSingleton<DeploymentCredentialProtector>();
        services.AddScoped<IGatewayDataPlane, ApisixDataPlane>();
        services.AddScoped<IGatewayAdminEndpointSelector, GatewayAdminEndpointSelector>();
        services.AddSingleton<Security.GatewaySecretProtector>();
        services.AddScoped<DeploymentCredentialStore>();
        services.AddScoped<Stores.PluginSchemaStore>();
        services.AddScoped<PluginSecretService>();
        services.AddScoped<PluginPolicyService>();
        services.AddScoped<PluginCatalogService>();
        services.AddScoped<PluginPackService>();
        services.AddScoped<PluginPackVersionService>();
        services.AddScoped<PluginSigningKeyService>();
        services.AddScoped<GatewayAgentCertificateService>();
        services.AddSingleton<GatewayAgentSessionHub>();
        services.AddSingleton<GatewayAgentRelay>();
        services.AddScoped<GatewayAgentService>();
        services.AddScoped<Grpc.GatewayAgentGrpcEndpoint>();
        services.AddScoped<PluginInstallationService>();
        services.AddScoped<PluginInstallationTargetPlanner>();
        services.AddScoped<PluginBundleService>();
        services.AddScoped<StreamProfileService>();
        services.AddScoped<StreamProfileTargetPlanner>();
        services.AddHostedService<Background.PluginInstallationWorker>();
        services.AddScoped<PluginPackReferenceService>();
        services.AddScoped<PluginOverrideService>();
        services.AddScoped<UnsafePluginService>();
        services.AddScoped<NativeResourceSecretService>();
        services.AddScoped<NativeResourceFactory>();
        services.AddScoped<NativeResourceService>();
        services.AddScoped<NativeResourceSettingsService>();
        services.AddScoped<ResourcePatchService>();
        services.AddScoped<GatewaySchemaValidator>();
        services.AddSingleton<ClusterLeaseStore>();

        services.AddScoped<DeploymentService>();
        services.AddScoped<GatewayGrantService>();
        services.AddScoped<GatewayInstanceService>();
        services.AddScoped<GatewayInstanceCapabilityService>();
        services.AddScoped<DeploymentProbeService>();
        services.AddScoped<GatewayRegistryQueryService>();
        services.AddScoped<GatewayRegistryService>();
        services.AddScoped<GatewayAppRegistrationService>();
        services.AddScoped<GatewayAppRegistryWriter>();
        services.AddScoped<GatewaySidecarEnrollmentService>();
        services.AddScoped<Cardo.Shared.IAppDeploymentLifecycleObserver, AppDeploymentGatewayObserver>();
        services.AddHostedService<Background.GatewayAppSyncWorker>();
        services.AddScoped<IdentityModeService>();
        services.AddScoped<DeploymentOfflineService>();
        services.AddScoped<CloneService>();
        services.AddScoped<ApplicationService>();
        services.AddScoped<RouteService>();
        services.AddScoped<RouteBindingService>();
        services.AddScoped<ClusterService>();
        services.AddScoped<GatewayCertificateBindingService>();
        services.AddScoped<GatewayCertificateBindingUsageService>();
        services.AddScoped<GatewayCertificatePushService>();
        services.AddScoped<CertificateBindingSyncStatusService>();
        services.AddScoped<Cardo.Certificates.Abstractions.ICertificateTarget, ApisixCertificateTarget>();
        services.AddScoped<Cardo.Certificates.Abstractions.IAcmeHttpChallengeResponder, ApisixHttpChallengeResponder>();
        services.AddHostedService<Background.CertificateBindingSyncRetryService>();
        services.AddHostedService<Background.CertificateBindingSyncStatusWorker>();
        services.AddScoped<ConsumerService>();
        services.AddScoped<CredentialService>();
        services.AddScoped<ConsumerGroupService>();
        services.AddScoped<GlobalPluginService>();
        services.AddScoped<GatewayBlocklistService>();
        services.AddScoped<PluginMetadataService>();
        services.AddScoped<CredentialSyncReleaseService>();
        services.AddSingleton<Background.CredentialSyncService>();
        services.AddHostedService(provider => provider.GetRequiredService<Background.CredentialSyncService>());
        services.AddSingleton<Compilation.GatewayCompiler>();
        services.AddScoped<GatewayCompilationService>();
        services.AddScoped<ChangesetService>();

        services.AddScoped<ApisixObservedReader>();
        services.AddScoped<ApisixPrecheckService>();
        services.AddSingleton<SecretScrubber>();
        services.AddScoped<ReleaseSnapshotLoader>();
        services.AddScoped<ReleaseService>();
        services.AddScoped<ReleaseApplier>();
        services.AddScoped<ReleaseVerification>();
        services.AddScoped<ReleaseCompensation>();
        services.AddScoped<ReleaseFinalizer>();
        services.AddScoped<ReleaseExecutor>();
        services.AddScoped<RoutePolicySwitcher>();
        services.AddScoped<DriftService>();
        services.AddScoped<DriftDispositionService>();
        services.AddScoped<CapabilityProfileService>();
        services.AddScoped<GatewayResourceBrowserService>();
        services.AddScoped<DeploymentBackupService>();
        services.AddScoped<DeploymentRestoreService>();
        services.AddScoped<Declarative.DeclarativeExportService>();
        services.AddScoped<Declarative.DeclarativeImportService>();
        services.AddScoped<ReconcileService>();
        services.AddScoped<Cardo.Shared.IGatewayOverviewProvider, GatewayOverviewService>();
        services.AddScoped<Cardo.Shared.IGatewayMapNodeProvider, GatewayMapNodeProvider>();
        services.AddHostedService<Background.ReleaseQueueService>();
        services.AddHostedService<Background.DeploymentHealthService>();
        services.AddHostedService<Background.DriftPollingService>();

        services.AddScoped<RoutePolicyStore>();
        services.AddScoped<RoutePolicyService>();

        return services;
    }

    public static IEndpointRouteBuilder MapGatewayControlEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGatewayProbeEndpoints();
        app.MapRoutePolicyEndpoints();
        app.MapDeploymentEndpoints();
        app.MapGatewayGrantEndpoints();
        app.MapInstanceEndpoints();
        app.MapRegistryEndpoints();
        app.MapApplicationEndpoints();
        app.MapRouteEndpoints();
        app.MapClusterEndpoints();
        app.MapChangesetEndpoints();
        app.MapReleaseEndpoints();
        app.MapDriftEndpoints();
        app.MapCapabilityEndpoints();
        app.MapResourceBrowserEndpoints();
        app.MapBackupEndpoints();
        app.MapDeclarativeEndpoints();
        app.MapPluginCatalogEndpoints();
        app.MapPluginPackEndpoints();
        app.MapPluginInstallationEndpoints();
        app.MapGatewayAgentEndpoints();
        app.MapStreamProfileEndpoints();
        app.MapAgentProtocolEndpoints();
        app.MapUnsafePluginEndpoints();
        app.MapNativeResourceEndpoints();
        app.MapResourcePatchEndpoints();
        app.MapCertificateBindingEndpoints();
        app.MapConsumerEndpoints();
        app.MapGlobalPluginEndpoints();
        app.MapBlocklistEndpoints();
        app.MapPluginMetadataEndpoints();
        app.MapResourceCatalogEndpoints();
        return app;
    }
}
