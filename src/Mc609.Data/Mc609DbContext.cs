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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(Mc609DbContext).Assembly);
}
