using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Data;

/// <summary>
/// 管理面数据上下文。运行面表（sessions、令牌等）由 Dapper 独占，不在此映射，
/// 归属规则见 docs/数据访问约定.md。
/// </summary>
public sealed class CardoDbContext(DbContextOptions<CardoDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<Passkey> Passkeys => Set<Passkey>();

    public DbSet<MfaRecoveryCode> MfaRecoveryCodes => Set<MfaRecoveryCode>();

    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();

    public DbSet<UserGroup> UserGroups => Set<UserGroup>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    public DbSet<OneTimeToken> OneTimeTokens => Set<OneTimeToken>();

    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<OidcClient> OidcClients => Set<OidcClient>();

    public DbSet<OidcClientRedirectUri> OidcClientRedirectUris => Set<OidcClientRedirectUri>();

    public DbSet<OidcClientSecret> OidcClientSecrets => Set<OidcClientSecret>();

    public DbSet<OidcClientAllowedResource> OidcClientAllowedResources => Set<OidcClientAllowedResource>();

    public DbSet<OidcClientAllowedScope> OidcClientAllowedScopes => Set<OidcClientAllowedScope>();

    public DbSet<OidcResource> OidcResources => Set<OidcResource>();

    public DbSet<OidcScope> OidcScopes => Set<OidcScope>();

    public DbSet<OidcConsent> OidcConsents => Set<OidcConsent>();

    public DbSet<OidcSigningKey> OidcSigningKeys => Set<OidcSigningKey>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<GatewayRoutePolicy> GatewayRoutePolicies => Set<GatewayRoutePolicy>();

    public DbSet<ControlEnvironment> ControlEnvironments => Set<ControlEnvironment>();

    public DbSet<GatewayDeployment> GatewayDeployments => Set<GatewayDeployment>();

    public DbSet<DeploymentCredential> DeploymentCredentials => Set<DeploymentCredential>();

    public DbSet<GatewayApplication> GatewayApplications => Set<GatewayApplication>();

    public DbSet<GatewayRoute> GatewayRoutes => Set<GatewayRoute>();

    public DbSet<GatewayUpstreamCluster> GatewayUpstreamClusters => Set<GatewayUpstreamCluster>();

    public DbSet<GatewayDestination> GatewayDestinations => Set<GatewayDestination>();

    public DbSet<GatewayCertificate> GatewayCertificates => Set<GatewayCertificate>();

    public DbSet<CertificateIssuer> CertificateIssuers => Set<CertificateIssuer>();

    public DbSet<CertificateOrder> CertificateOrders => Set<CertificateOrder>();

    public DbSet<CertificateAlertState> CertificateAlertStates => Set<CertificateAlertState>();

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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(CardoDbContext).Assembly);
}
