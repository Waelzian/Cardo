using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations.Idp
{
    /// <inheritdoc />
    public partial class Phase5AuditorRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 安全审计中心只读角色：可查审计、网关、节点与应用，不可写。
            migrationBuilder.Sql("""
                INSERT INTO identity.roles (id, name, normalized_name, description, is_builtin, created_at, updated_at)
                VALUES ('55555555-5555-4555-8555-555555555555', 'platform-auditor', 'PLATFORM-AUDITOR',
                        '平台审计员，只读查看审计、网关、节点与应用', true, now(), now())
                ON CONFLICT (normalized_name) DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT r.id, p
                FROM identity.roles r
                CROSS JOIN unnest(ARRAY[
                    'platform.read', 'audit.read', 'gateway.read', 'servers.read', 'apps.read', 'users.read'
                ]) AS p
                WHERE r.normalized_name = 'PLATFORM-AUDITOR'
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM identity.role_permissions
                WHERE role_id = '55555555-5555-4555-8555-555555555555'::uuid;

                DELETE FROM identity.roles
                WHERE id = '55555555-5555-4555-8555-555555555555'::uuid;
                """);
        }
    }
}
