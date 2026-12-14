using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3ServerControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "server");

            migrationBuilder.CreateTable(
                name: "servers",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    hostname = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    display_address = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    environment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tags = table.Column<string>(type: "jsonb", nullable: false),
                    read_only = table.Column<bool>(type: "boolean", nullable: false),
                    allowed_roots = table.Column<string>(type: "jsonb", nullable: false),
                    approval_actions = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_servers", x => x.id);
                    table.CheckConstraint("ck_servers_status", "status IN ('active', 'disabled')");
                    table.ForeignKey(
                        name: "fk_servers_control_environments_environment_id",
                        column: x => x.environment_id,
                        principalSchema: "control",
                        principalTable: "environments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "agent_certificates",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    previous_serial = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    previous_serial_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_agent_certificates", x => x.id);
                    table.ForeignKey(
                        name: "fk_agent_certificates_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "agent_enrollment_tokens",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_agent_enrollment_tokens", x => x.id);
                    table.ForeignKey(
                        name: "fk_agent_enrollment_tokens_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_server_agent_certificates_serial",
                schema: "server",
                table: "agent_certificates",
                column: "serial");

            migrationBuilder.CreateIndex(
                name: "ix_server_agent_certificates_server_id",
                schema: "server",
                table: "agent_certificates",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_server_id",
                schema: "server",
                table: "agent_enrollment_tokens",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "ix_server_agent_enrollment_tokens_expires_at",
                schema: "server",
                table: "agent_enrollment_tokens",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_server_agent_enrollment_tokens_token_hash",
                schema: "server",
                table: "agent_enrollment_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_servers_environment_id",
                schema: "server",
                table: "servers",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_servers_name",
                schema: "server",
                table: "servers",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_servers_status",
                schema: "server",
                table: "servers",
                column: "status");

            // 运行态表由 Dapper 独占，CardoDbContext 不映射；Schema 只由本迁移创建。
            migrationBuilder.Sql(
                """
                CREATE TABLE server.server_agents (
                    server_id uuid NOT NULL,
                    status text NOT NULL DEFAULT 'offline',
                    agent_version text,
                    os text,
                    arch text,
                    kernel text,
                    cpu_cores integer NOT NULL DEFAULT 0,
                    memory_total_bytes bigint NOT NULL DEFAULT 0,
                    capabilities jsonb NOT NULL DEFAULT '{}'::jsonb,
                    host_instance text,
                    connected_at timestamptz,
                    last_heartbeat_at timestamptz,
                    last_error text,
                    CONSTRAINT pk_server_agents PRIMARY KEY (server_id),
                    CONSTRAINT fk_server_agents_servers_server_id FOREIGN KEY (server_id)
                        REFERENCES server.servers (id) ON DELETE CASCADE
                );
                """);

            migrationBuilder.Sql(
                """
                CREATE TABLE server.server_metric_samples (
                    id bigserial PRIMARY KEY,
                    server_id uuid NOT NULL,
                    sampled_at timestamptz NOT NULL DEFAULT now(),
                    cpu_percent double precision NOT NULL DEFAULT 0,
                    memory_used_bytes bigint NOT NULL DEFAULT 0,
                    memory_total_bytes bigint NOT NULL DEFAULT 0,
                    load_1m double precision NOT NULL DEFAULT 0,
                    net_rx_bytes_sec double precision NOT NULL DEFAULT 0,
                    net_tx_bytes_sec double precision NOT NULL DEFAULT 0,
                    disks jsonb NOT NULL DEFAULT '[]'::jsonb,
                    CONSTRAINT fk_server_metric_samples_servers_server_id FOREIGN KEY (server_id)
                        REFERENCES server.servers (id) ON DELETE CASCADE
                );

                CREATE INDEX ix_server_metric_samples_server_id_sampled_at
                    ON server.server_metric_samples (server_id, sampled_at DESC);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS server.server_metric_samples;");
            migrationBuilder.Sql("DROP TABLE IF EXISTS server.server_agents;");

            migrationBuilder.DropTable(
                name: "agent_certificates",
                schema: "server");

            migrationBuilder.DropTable(
                name: "agent_enrollment_tokens",
                schema: "server");

            migrationBuilder.DropTable(
                name: "servers",
                schema: "server");
        }
    }
}
