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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(CardoDbContext).Assembly);
}
