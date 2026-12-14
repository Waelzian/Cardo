using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3ServerOps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "file_transfers",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    path = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_file_transfers", x => x.id);
                    table.CheckConstraint("ck_server_file_transfers_direction", "direction IN ('upload', 'download', 'operation')");
                    table.ForeignKey(
                        name: "fk_file_transfers_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "server_commands",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approval_required = table.Column<bool>(type: "boolean", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    exit_code = table.Column<int>(type: "integer", nullable: true),
                    output = table.Column<string>(type: "text", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_commands", x => x.id);
                    table.CheckConstraint("ck_server_commands_status", "status IN ('pending_approval', 'queued', 'running', 'succeeded', 'failed', 'rejected')");
                    table.ForeignKey(
                        name: "fk_server_commands_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "terminal_sessions",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shell = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cols = table.Column<int>(type: "integer", nullable: false),
                    rows = table.Column<int>(type: "integer", nullable: false),
                    opened_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    bytes_recorded = table.Column<long>(type: "bigint", nullable: false),
                    recording_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_terminal_sessions", x => x.id);
                    table.CheckConstraint("ck_server_terminal_sessions_status", "status IN ('open', 'closed')");
                    table.ForeignKey(
                        name: "fk_terminal_sessions_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_server_file_transfers_server_id_started_at",
                schema: "server",
                table: "file_transfers",
                columns: new[] { "server_id", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_server_commands_server_id_requested_at",
                schema: "server",
                table: "server_commands",
                columns: new[] { "server_id", "requested_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_server_commands_status",
                schema: "server",
                table: "server_commands",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_server_terminal_sessions_server_id_opened_at",
                schema: "server",
                table: "terminal_sessions",
                columns: new[] { "server_id", "opened_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_server_terminal_sessions_status",
                schema: "server",
                table: "terminal_sessions",
                column: "status");

            // 服务/容器最新快照由 Dapper 独占，CardoDbContext 不映射；Schema 只由本迁移创建。
            migrationBuilder.Sql(
                """
                CREATE TABLE server.server_inventory_snapshots (
                    server_id uuid NOT NULL,
                    collected_at timestamptz NOT NULL DEFAULT now(),
                    services jsonb NOT NULL DEFAULT '[]'::jsonb,
                    containers jsonb NOT NULL DEFAULT '[]'::jsonb,
                    error text,
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT pk_server_inventory_snapshots PRIMARY KEY (server_id),
                    CONSTRAINT fk_server_inventory_snapshots_servers_server_id FOREIGN KEY (server_id)
                        REFERENCES server.servers (id) ON DELETE CASCADE
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS server.server_inventory_snapshots;");

            migrationBuilder.DropTable(
                name: "file_transfers",
                schema: "server");

            migrationBuilder.DropTable(
                name: "server_commands",
                schema: "server");

            migrationBuilder.DropTable(
                name: "terminal_sessions",
                schema: "server");
        }
    }
}
