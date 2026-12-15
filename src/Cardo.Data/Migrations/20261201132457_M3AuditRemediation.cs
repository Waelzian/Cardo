using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3AuditRemediation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "files_enabled",
                schema: "server",
                table: "servers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "terminal_enabled",
                schema: "server",
                table: "servers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // 回填：原 allowed_roots 非空的服务器保留文件能力；既有服务器保留终端能力。
            migrationBuilder.Sql(
                """
                UPDATE server.servers
                SET files_enabled = CASE
                        WHEN allowed_roots IS NOT NULL
                             AND jsonb_typeof(allowed_roots) = 'array'
                             AND jsonb_array_length(allowed_roots) > 0
                        THEN true
                        ELSE false
                    END,
                    terminal_enabled = true
                WHERE deleted_at IS NULL
                """);

            migrationBuilder.DropColumn(
                name: "allowed_roots",
                schema: "server",
                table: "servers");

            migrationBuilder.AddColumn<string>(
                name: "close_reason",
                schema: "server",
                table: "terminal_sessions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "idempotency_key",
                schema: "server",
                table: "server_commands",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_server_commands_server_id_idempotency_key",
                schema: "server",
                table: "server_commands",
                columns: new[] { "server_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            // 运行态默认值与一致性补丁由后续 M3AuditRemediationGuards 迁移处理。
            migrationBuilder.Sql(
                """
                ALTER TABLE server.server_agents
                    ALTER COLUMN capabilities SET DEFAULT '[]'::jsonb;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_server_commands_server_id_idempotency_key",
                schema: "server",
                table: "server_commands");

            migrationBuilder.DropColumn(
                name: "close_reason",
                schema: "server",
                table: "terminal_sessions");

            migrationBuilder.DropColumn(
                name: "files_enabled",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "terminal_enabled",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "idempotency_key",
                schema: "server",
                table: "server_commands");

            migrationBuilder.AddColumn<string>(
                name: "allowed_roots",
                schema: "server",
                table: "servers",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }
    }
}
