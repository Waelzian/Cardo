using Dapper;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>审批资格查询：统计除指定用户外仍处于 active 且拥有审批权限的用户。</summary>
public sealed class ApprovalPeerService(NpgsqlDataSource dataSource)
{
    private const string Sql = """
        SELECT EXISTS (
            SELECT 1
            FROM identity.users u
            WHERE u.id <> @excludedUserId
              AND u.status = 'active'
              AND EXISTS (
                  SELECT 1
                  FROM identity.role_assignments ra
                  LEFT JOIN identity.group_members gm
                    ON gm.group_id = ra.group_id AND gm.user_id = u.id
                  JOIN identity.role_permissions rp ON rp.role_id = ra.role_id
                  WHERE (ra.user_id = u.id OR gm.user_id = u.id)
                    AND rp.permission IN ('platform.admin', 'servers.approve', 'apps.approve')
              )
        )
        """;

    public async Task<bool> HasOtherApproverAsync(
        Guid excludedUserId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            Sql,
            new { excludedUserId },
            cancellationToken: cancellationToken));
    }
}
