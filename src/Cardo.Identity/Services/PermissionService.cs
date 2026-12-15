using Cardo.Identity.Models;
using Cardo.Shared;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 读取用户的有效权限。权限来源是直接分配的角色与用户组继承的角色，按并集计算；
/// 聚合查询合并为单条 SQL，并经由 <see cref="PermissionSnapshotCache"/> 进程内缓存。
/// </summary>
public sealed class PermissionService(
    NpgsqlDataSource dataSource,
    PermissionSnapshotCache cache)
{
    public Task<PermissionsSnapshot> GetAsync(Guid userId, CancellationToken cancellationToken)
        => cache.GetOrLoadAsync(userId, ct => LoadAsync(userId, ct), cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetEffectiveRoleIdsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT ra.role_id
            FROM identity.role_assignments ra
            WHERE ra.user_id = @userId
            UNION
            SELECT ra.role_id
            FROM identity.role_assignments ra
            JOIN identity.group_members gm ON gm.group_id = ra.group_id
            WHERE gm.user_id = @userId
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        return ids.Distinct().ToList();
    }

    private async Task<PermissionsSnapshot> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        const string sql = """
            WITH effective_roles AS (
                SELECT ra.role_id
                FROM identity.role_assignments ra
                WHERE ra.user_id = @userId
                UNION
                SELECT ra.role_id
                FROM identity.role_assignments ra
                JOIN identity.group_members gm ON gm.group_id = ra.group_id
                WHERE gm.user_id = @userId
            )
            SELECT r.name AS role_name, rp.permission AS permission
            FROM effective_roles er
            JOIN identity.roles r ON r.id = er.role_id
            LEFT JOIN identity.role_permissions rp ON rp.role_id = er.role_id
            ORDER BY r.name, rp.permission
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<RolePermissionRow>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        var roles = new List<string>();
        var permissions = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (!roles.Contains(row.RoleName, StringComparer.Ordinal))
            {
                roles.Add(row.RoleName);
            }

            if (!string.IsNullOrWhiteSpace(row.Permission))
            {
                permissions.Add(row.Permission);
            }
        }

        roles.Sort(StringComparer.Ordinal);
        var sortedPermissions = permissions.OrderBy(x => x, StringComparer.Ordinal).ToList();

        return new PermissionsSnapshot(
            sortedPermissions,
            roles,
            permissions.Contains(CardoPermissions.PlatformAdmin));
    }

    private sealed class RolePermissionRow
    {
        public string RoleName { get; set; } = string.Empty;

        public string? Permission { get; set; }
    }
}
