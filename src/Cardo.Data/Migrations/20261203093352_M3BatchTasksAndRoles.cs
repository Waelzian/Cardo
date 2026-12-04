using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3BatchTasksAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 批量命令所需的最小 RBAC 角色：运算符可提交，审批员只负责审批。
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
                FROM unnest(ARRAY[
                    'platform.read',
                    'servers.read', 'servers.write', 'servers.operate', 'servers.files', 'servers.terminal'
                ]) AS p
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '44444444-4444-4444-8444-444444444444'::uuid, p
                FROM unnest(ARRAY['platform.read', 'servers.read', 'servers.approve']) AS p
                ON CONFLICT DO NOTHING;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "task_id",
                schema: "server",
                table: "server_commands",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "server_tasks",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    target_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    target_detail = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_tasks", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_server_commands_task_id",
                schema: "server",
                table: "server_commands",
                column: "task_id");

            migrationBuilder.CreateIndex(
                name: "ix_server_tasks_created_at_id",
                schema: "server",
                table: "server_tasks",
                columns: new[] { "created_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_server_tasks_idempotency_key",
                schema: "server",
                table: "server_tasks",
                column: "idempotency_key",
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_server_commands_server_tasks_task_id",
                schema: "server",
                table: "server_commands",
                column: "task_id",
                principalSchema: "server",
                principalTable: "server_tasks",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_server_commands_server_tasks_task_id",
                schema: "server",
                table: "server_commands");

            migrationBuilder.DropTable(
                name: "server_tasks",
                schema: "server");

            migrationBuilder.DropIndex(
                name: "ix_server_commands_task_id",
                schema: "server",
                table: "server_commands");

            migrationBuilder.DropColumn(
                name: "task_id",
                schema: "server",
                table: "server_commands");

            migrationBuilder.Sql("""
                DELETE FROM identity.role_assignments
                WHERE role_id IN (
                    '33333333-3333-4333-8333-333333333333'::uuid,
                    '44444444-4444-4444-8444-444444444444'::uuid);

                DELETE FROM identity.role_permissions
                WHERE role_id IN (
                    '33333333-3333-4333-8333-333333333333'::uuid,
                    '44444444-4444-4444-8444-444444444444'::uuid);

                DELETE FROM identity.roles
                WHERE id IN (
                    '33333333-3333-4333-8333-333333333333'::uuid,
                    '44444444-4444-4444-8444-444444444444'::uuid);
                """);
        }
    }
}
