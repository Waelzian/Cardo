using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedBuiltinRolesAndScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 内置角色、权限与平台 Scope。ID 与 CardoRoles / CardoScopes 中的常量保持一致。
            // 初始迁移只建表，干净库的初始化向导依赖这些内置行，因此在这里幂等补齐。
            migrationBuilder.Sql("""
                INSERT INTO identity.roles (id, name, normalized_name, description, is_builtin, created_at, updated_at)
                VALUES
                    ('11111111-1111-4111-8111-111111111111', 'platform-admin', 'PLATFORM-ADMIN',
                     '平台管理员，拥有全部权限', true, now(), now()),
                    ('22222222-2222-4222-8222-222222222222', 'platform-viewer', 'PLATFORM-VIEWER',
                     '只读管理员，可查看但不能修改', true, now(), now())
                ON CONFLICT (normalized_name) DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '11111111-1111-4111-8111-111111111111'::uuid, p
                FROM unnest(ARRAY['platform.admin']) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '22222222-2222-4222-8222-222222222222'::uuid, p
                FROM unnest(ARRAY[
                    'platform.read',
                    'platform.settings.read',
                    'users.read',
                    'groups.read',
                    'sessions.read',
                    'clients.read',
                    'resources.read',
                    'roles.read',
                    'signing_keys.read',
                    'audit.read',
                    'gateway.read'
                ]) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO oidc.scopes
                    (id, name, resource_id, display_name, description, is_builtin, created_at, updated_at)
                VALUES
                    ('33333333-3333-4333-8333-333333333331', 'openid', NULL,
                     '登录身份', '请求 ID Token 和稳定的用户标识。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333332', 'profile', NULL,
                     '基本资料', '显示名称、登录名和资料更新时间。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333333', 'email', NULL,
                     '邮箱', '邮箱地址和验证状态。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333334', 'groups', NULL,
                     '用户组', '用户所属的用户组名称。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333335', 'offline_access', NULL,
                     '离线访问', '允许应用在用户不活跃时使用刷新令牌。', true, now(), now()),
                    ('33333333-3333-4333-8333-333333333336', 'profile:write', NULL,
                     '资料写入', '修改用户自己的显示名称。', true, now(), now())
                ON CONFLICT (name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM oidc.scopes
                WHERE id IN (
                    '33333333-3333-4333-8333-333333333331',
                    '33333333-3333-4333-8333-333333333332',
                    '33333333-3333-4333-8333-333333333333',
                    '33333333-3333-4333-8333-333333333334',
                    '33333333-3333-4333-8333-333333333335',
                    '33333333-3333-4333-8333-333333333336'
                );

                DELETE FROM identity.roles
                WHERE id IN (
                    '11111111-1111-4111-8111-111111111111',
                    '22222222-2222-4222-8222-222222222222'
                );
                """);
        }
    }
}
