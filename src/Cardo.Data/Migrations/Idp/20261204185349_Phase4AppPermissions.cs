using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations.Idp
{
    /// <inheritdoc />
    public partial class Phase4AppPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO identity.roles (id, name, normalized_name, description, is_builtin, created_at, updated_at)
                VALUES
                    ('33333333-3333-4333-8333-333333333333', 'platform-operator', 'PLATFORM-OPERATOR',
                     '平台运算符，可执行服务器运维命令', true, now(), now()),
                    ('44444444-4444-4444-8444-444444444444', 'platform-approver', 'PLATFORM-APPROVER',
                     '平台审批员，可审批高危服务器命令', true, now(), now())
                ON CONFLICT (normalized_name) DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '33333333-3333-4333-8333-333333333333'::uuid, p
                FROM unnest(ARRAY['platform.read', 'servers.read', 'servers.write', 'servers.operate',
                                  'servers.files', 'servers.terminal',
                                  'apps.read', 'apps.write', 'apps.deploy']) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '44444444-4444-4444-8444-444444444444'::uuid, p
                FROM unnest(ARRAY['platform.read', 'servers.read', 'servers.approve',
                                  'apps.read', 'apps.approve']) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '22222222-2222-4222-8222-222222222222'::uuid, p
                FROM unnest(ARRAY['apps.read']) AS p
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM identity.role_permissions
                WHERE permission LIKE 'apps.%'
                  AND role_id IN (
                      '22222222-2222-4222-8222-222222222222'::uuid,
                      '33333333-3333-4333-8333-333333333333'::uuid,
                      '44444444-4444-4444-8444-444444444444'::uuid);
                """);
        }
    }
}
