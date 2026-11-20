using Mc609.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Data;

/// <summary>
/// 管理面数据上下文。运行面表（sessions、令牌等）由 Dapper 独占，不在此映射，
/// 归属规则见 docs/数据访问约定.md。
/// </summary>
public sealed class Mc609DbContext(DbContextOptions<Mc609DbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<Passkey> Passkeys => Set<Passkey>();

    public DbSet<UserGroup> UserGroups => Set<UserGroup>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    public DbSet<OneTimeToken> OneTimeTokens => Set<OneTimeToken>();

    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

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

    public DbSet<GatewayApplication> GatewayApplications => Set<GatewayApplication>();

    public DbSet<GatewayRoute> GatewayRoutes => Set<GatewayRoute>();

    public DbSet<GatewayCluster> GatewayClusters => Set<GatewayCluster>();

    public DbSet<GatewayDestination> GatewayDestinations => Set<GatewayDestination>();

    public DbSet<GatewayConfigSnapshot> GatewayConfigSnapshots => Set<GatewayConfigSnapshot>();

    public DbSet<GatewayPublishedPointer> GatewayPublishedPointers => Set<GatewayPublishedPointer>();

    public DbSet<GatewayPublishRecord> GatewayPublishRecords => Set<GatewayPublishRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(Mc609DbContext).Assembly);
}
