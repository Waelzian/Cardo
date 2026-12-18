using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Data;

/// <summary>
/// 控制面数据上下文：control / gateway / server / platform。身份与 OIDC 实体归 IdpDbContext，
/// 只在 IdP 进程与 cardo_idp 库使用。运行面表（令牌等）由 Dapper 独占，不在此映射，
/// 模块归属见 AGENTS.md 的分层与单向依赖约定。
/// </summary>
public sealed class CardoDbContext(DbContextOptions<CardoDbContext> options) : DbContext(options)
{
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<PanelSession> PanelSessions => Set<PanelSession>();

    public DbSet<BreakGlassCredential> BreakGlassCredentials => Set<BreakGlassCredential>();

    public DbSet<GatewayRoutePolicy> GatewayRoutePolicies => Set<GatewayRoutePolicy>();

    public DbSet<GatewayDeployment> GatewayDeployments => Set<GatewayDeployment>();

    public DbSet<GatewayInstance> GatewayInstances => Set<GatewayInstance>();

    public DbSet<GatewayEndpoint> GatewayEndpoints => Set<GatewayEndpoint>();

    public DbSet<DeploymentCredential> DeploymentCredentials => Set<DeploymentCredential>();

    public DbSet<GatewayApplication> GatewayApplications => Set<GatewayApplication>();

    public DbSet<GatewayRoute> GatewayRoutes => Set<GatewayRoute>();

    public DbSet<GatewayUpstreamCluster> GatewayUpstreamClusters => Set<GatewayUpstreamCluster>();

    public DbSet<GatewayDestination> GatewayDestinations => Set<GatewayDestination>();

    public DbSet<Certificate> Certificates => Set<Certificate>();

    public DbSet<CertificateIssuer> CertificateIssuers => Set<CertificateIssuer>();

    public DbSet<CertificateOrder> CertificateOrders => Set<CertificateOrder>();

    public DbSet<GatewayCertificateBinding> GatewayCertificateBindings => Set<GatewayCertificateBinding>();

    public DbSet<GatewayConsumer> GatewayConsumers => Set<GatewayConsumer>();

    public DbSet<GatewayConsumerGroup> GatewayConsumerGroups => Set<GatewayConsumerGroup>();

    public DbSet<GatewayConsumerCredential> GatewayConsumerCredentials => Set<GatewayConsumerCredential>();

    public DbSet<GatewayRouteConsumerBinding> GatewayRouteConsumerBindings => Set<GatewayRouteConsumerBinding>();

    public DbSet<GatewayGlobalPlugin> GatewayGlobalPlugins => Set<GatewayGlobalPlugin>();

    public DbSet<GatewayPluginSecret> GatewayPluginSecrets => Set<GatewayPluginSecret>();

    public DbSet<SnapshotSecret> SnapshotSecrets => Set<SnapshotSecret>();

    public DbSet<GatewayPluginCatalogEntry> GatewayPluginCatalogEntries => Set<GatewayPluginCatalogEntry>();

    public DbSet<GatewayPluginMetadata> GatewayPluginMetadata => Set<GatewayPluginMetadata>();

    public DbSet<GatewayPluginPack> GatewayPluginPacks => Set<GatewayPluginPack>();

    public DbSet<GatewayPluginPackVersion> GatewayPluginPackVersions => Set<GatewayPluginPackVersion>();

    public DbSet<GatewayPluginSigningKey> GatewayPluginSigningKeys => Set<GatewayPluginSigningKey>();

    public DbSet<GatewayAgentCa> GatewayAgentCas => Set<GatewayAgentCa>();

    public DbSet<GatewayAgent> GatewayAgents => Set<GatewayAgent>();

    public DbSet<GatewayAgentEnrollmentToken> GatewayAgentEnrollmentTokens => Set<GatewayAgentEnrollmentToken>();

    public DbSet<GatewayAgentCommand> GatewayAgentCommands => Set<GatewayAgentCommand>();

    public DbSet<GatewayPluginInstallation> GatewayPluginInstallations => Set<GatewayPluginInstallation>();

    public DbSet<GatewayPluginInstallationStep> GatewayPluginInstallationSteps => Set<GatewayPluginInstallationStep>();

    public DbSet<GatewayStreamProfile> GatewayStreamProfiles => Set<GatewayStreamProfile>();

    public DbSet<GatewayPluginOverride> GatewayPluginOverrides => Set<GatewayPluginOverride>();

    public DbSet<UnsafePluginRequest> UnsafePluginRequests => Set<UnsafePluginRequest>();

    public DbSet<ConfigSnapshot> ConfigSnapshots => Set<ConfigSnapshot>();

    public DbSet<SnapshotResource> SnapshotResources => Set<SnapshotResource>();

    public DbSet<GatewayRelease> GatewayReleases => Set<GatewayRelease>();

    public DbSet<ReleaseStep> ReleaseSteps => Set<ReleaseStep>();

    public DbSet<ObservedResource> ObservedResources => Set<ObservedResource>();

    public DbSet<DriftReport> DriftReports => Set<DriftReport>();

    public DbSet<DriftDisposition> DriftDispositions => Set<DriftDisposition>();

    public DbSet<DeploymentCapability> DeploymentCapabilities => Set<DeploymentCapability>();

    public DbSet<ReconcileRun> ReconcileRuns => Set<ReconcileRun>();

    public DbSet<GatewayResourcePatch> GatewayResourcePatches => Set<GatewayResourcePatch>();

    public DbSet<GatewayNativeResource> GatewayNativeResources => Set<GatewayNativeResource>();

    public DbSet<GatewayNativeResourceSecret> GatewayNativeResourceSecrets => Set<GatewayNativeResourceSecret>();

    public DbSet<ServerNode> Servers => Set<ServerNode>();

    public DbSet<ServerEnrollmentToken> ServerEnrollmentTokens => Set<ServerEnrollmentToken>();

    public DbSet<ServerAgentCertificate> ServerAgentCertificates => Set<ServerAgentCertificate>();

    public DbSet<ServerCommand> ServerCommands => Set<ServerCommand>();

    public DbSet<ServerTask> ServerTasks => Set<ServerTask>();

    public DbSet<AlertRule> AlertRules => Set<AlertRule>();

    public DbSet<AlertEvent> AlertEvents => Set<AlertEvent>();

    public DbSet<AgentRelease> AgentReleases => Set<AgentRelease>();

    public DbSet<AgentUpdateJob> AgentUpdateJobs => Set<AgentUpdateJob>();

    public DbSet<AgentUpdateTarget> AgentUpdateTargets => Set<AgentUpdateTarget>();

    public DbSet<ServerTerminalSession> ServerTerminalSessions => Set<ServerTerminalSession>();

    public DbSet<ServerFileTransfer> ServerFileTransfers => Set<ServerFileTransfer>();

    public DbSet<ServerCommandTemplate> ServerCommandTemplates => Set<ServerCommandTemplate>();

    public DbSet<AppPackage> AppPackages => Set<AppPackage>();

    public DbSet<AppPackageVersion> AppPackageVersions => Set<AppPackageVersion>();

    public DbSet<AppDeployment> AppDeployments => Set<AppDeployment>();

    public DbSet<AppDeploymentRevision> AppDeploymentRevisions => Set<AppDeploymentRevision>();

    public DbSet<AppDeploymentOperation> AppDeploymentOperations => Set<AppDeploymentOperation>();

    public DbSet<AppDeploymentStep> AppDeploymentSteps => Set<AppDeploymentStep>();

    public DbSet<AppDeploymentPort> AppDeploymentPorts => Set<AppDeploymentPort>();

    public DbSet<PlatformAlertEvent> PlatformAlertEvents => Set<PlatformAlertEvent>();

    public DbSet<AlertNotificationChannel> AlertNotificationChannels => Set<AlertNotificationChannel>();

    public DbSet<GatewayMetricRollup> GatewayMetricRollups => Set<GatewayMetricRollup>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<WorkspaceEnvironment> Environments => Set<WorkspaceEnvironment>();

    public DbSet<EnvironmentMembership> EnvironmentMemberships => Set<EnvironmentMembership>();

    public DbSet<GatewayEnvironmentGrant> GatewayEnvironmentGrants => Set<GatewayEnvironmentGrant>();

    public DbSet<NodeEnvironmentGrant> NodeEnvironmentGrants => Set<NodeEnvironmentGrant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(CardoDbContext).Assembly,
            type => !typeof(IIdpConfiguration).IsAssignableFrom(type));
}
