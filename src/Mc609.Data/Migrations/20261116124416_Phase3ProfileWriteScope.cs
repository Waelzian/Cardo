using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase3ProfileWriteScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 账户 API 的写入范围。ID 与 Mc609Scopes.ProfileWriteId 保持一致。
            migrationBuilder.Sql("""
                INSERT INTO oidc.scopes
                    (id, name, resource_id, display_name, description, is_builtin, created_at, updated_at)
                VALUES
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
                WHERE name = 'profile:write' AND is_builtin = true;
                """);
        }
    }
}
