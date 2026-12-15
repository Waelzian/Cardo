using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Data;

/// <summary>
/// 身份库上下文：identity / oidc / idp 三个 schema，只由 IdP 进程使用。
/// 运行面表（sessions、令牌、授权码、设备码）继续由 Dapper 独占；
/// 本上下文只映射管理面实体，与 CardoDbContext 的配置集合互不重叠。
/// </summary>
public sealed class IdpDbContext(DbContextOptions<IdpDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<Credential> Credentials => Set<Credential>();

    public DbSet<Passkey> Passkeys => Set<Passkey>();

    public DbSet<MfaRecoveryCode> MfaRecoveryCodes => Set<MfaRecoveryCode>();

    public DbSet<LoginChallenge> LoginChallenges => Set<LoginChallenge>();

    public DbSet<UserGroup> UserGroups => Set<UserGroup>();

    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();

    public DbSet<OneTimeToken> OneTimeTokens => Set<OneTimeToken>();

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

    public DbSet<IdpSetting> IdpSettings => Set<IdpSetting>();

    public DbSet<IdpAuditEvent> IdpAuditEvents => Set<IdpAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(IdpDbContext).Assembly,
            type => typeof(IIdpConfiguration).IsAssignableFrom(type));
}
