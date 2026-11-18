using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4Preplan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "include_email_claim",
                schema: "oidc",
                table: "resources",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "include_groups_claim",
                schema: "oidc",
                table: "resources",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // identity.sessions 由 Dapper 独占，EF 不映射，因此列变更使用原始 SQL。
            // 旧会话按创建时间补算 7 天绝对寿命；已越过绝对寿命的会话同时收紧滑动过期时间。
            migrationBuilder.Sql(
                """
                ALTER TABLE identity.sessions ADD COLUMN absolute_expires_at timestamp with time zone;
                ALTER TABLE identity.sessions ADD COLUMN elevated_at timestamp with time zone;
                ALTER TABLE identity.sessions ADD COLUMN elevated_method character varying(16);

                UPDATE identity.sessions
                SET absolute_expires_at = created_at + interval '168 hours'
                WHERE absolute_expires_at IS NULL;

                UPDATE identity.sessions
                SET expires_at = LEAST(expires_at, absolute_expires_at)
                WHERE expires_at > absolute_expires_at;

                ALTER TABLE identity.sessions ALTER COLUMN absolute_expires_at SET NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "include_email_claim",
                schema: "oidc",
                table: "resources");

            migrationBuilder.DropColumn(
                name: "include_groups_claim",
                schema: "oidc",
                table: "resources");

            migrationBuilder.Sql(
                """
                ALTER TABLE identity.sessions DROP COLUMN IF EXISTS elevated_method;
                ALTER TABLE identity.sessions DROP COLUMN IF EXISTS elevated_at;
                ALTER TABLE identity.sessions DROP COLUMN IF EXISTS absolute_expires_at;
                """);
        }
    }
}
