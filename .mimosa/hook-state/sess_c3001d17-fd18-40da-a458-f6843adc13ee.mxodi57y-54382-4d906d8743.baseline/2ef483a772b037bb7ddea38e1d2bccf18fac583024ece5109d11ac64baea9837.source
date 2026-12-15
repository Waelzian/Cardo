using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayInstances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_admin_url",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.AddColumn<Guid>(
                name: "instance_id",
                schema: "gateway",
                table: "gateway_agents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "gateway_instances",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    agent_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    host_node_id = table.Column<Guid>(type: "uuid", nullable: true),
                    runtime_provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    runtime_resource_ref = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    runtime_config_hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    stream_port_range_start = table.Column<int>(type: "integer", nullable: true),
                    stream_port_range_end = table.Column<int>(type: "integer", nullable: true),
                    stream_port_range_source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    observed_port_mappings = table.Column<string>(type: "jsonb", nullable: false),
                    runtime_limits = table.Column<string>(type: "jsonb", nullable: false),
                    apisix_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    last_health_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_health_latency_ms = table.Column<int>(type: "integer", nullable: true),
                    last_health_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    last_health_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_instances", x => x.id);
                    table.CheckConstraint("ck_gateway_instances_agent_mode", "agent_mode IN ('external', 'sidecar', 'none')");
                    table.CheckConstraint("ck_gateway_instances_health", "last_health_status IN ('unknown', 'healthy', 'unreachable', 'unauthorized', 'degraded', 'disabled')");
                    table.CheckConstraint("ck_gateway_instances_role", "role IN ('primary', 'member')");
                    table.ForeignKey(
                        name: "fk_gateway_instances_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gateway_instances_servers_host_node_id",
                        column: x => x.host_node_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "gateway_endpoints",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    scheme = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    host = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    port = table.Column<int>(type: "integer", nullable: false),
                    path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tls_verify = table.Column<bool>(type: "boolean", nullable: false),
                    credential_id = table.Column<Guid>(type: "uuid", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_endpoints", x => x.id);
                    table.CheckConstraint("ck_gateway_endpoints_role", "role IN ('admin', 'metrics', 'http', 'https', 'tcp', 'udp')");
                    table.CheckConstraint("ck_gateway_endpoints_scheme", "scheme IN ('http', 'https', 'tcp', 'udp')");
                    table.CheckConstraint("ck_gateway_endpoints_scope", "scope IN ('loopback', 'internal', 'public')");
                    table.CheckConstraint("ck_gateway_endpoints_source", "source IN ('declared', 'observed', 'legacy')");
                    table.ForeignKey(
                        name: "fk_gateway_endpoints_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gateway_endpoints_gateway_instances_instance_id",
                        column: x => x.instance_id,
                        principalSchema: "gateway",
                        principalTable: "gateway_instances",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_admin_url",
                schema: "control",
                table: "gateway_deployments",
                column: "admin_url");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_agents_instance_id",
                schema: "gateway",
                table: "gateway_agents",
                column: "instance_id",
                unique: true,
                filter: "instance_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_endpoints_deployment_id_role",
                schema: "gateway",
                table: "gateway_endpoints",
                columns: new[] { "deployment_id", "role" });

            migrationBuilder.CreateIndex(
                name: "ix_gateway_endpoints_instance_id",
                schema: "gateway",
                table: "gateway_endpoints",
                column: "instance_id");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_endpoints_instance_id_role_scheme_host_port_path",
                schema: "gateway",
                table: "gateway_endpoints",
                columns: new[] { "instance_id", "role", "scheme", "host", "port", "path" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_endpoints_scheme_host_port_path",
                schema: "gateway",
                table: "gateway_endpoints",
                columns: new[] { "scheme", "host", "port", "path" },
                unique: true,
                filter: "role = 'admin' AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_instances_deployment_id",
                schema: "gateway",
                table: "gateway_instances",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_instances_deployment_id_name",
                schema: "gateway",
                table: "gateway_instances",
                columns: new[] { "deployment_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_instances_host_node_id",
                schema: "gateway",
                table: "gateway_instances",
                column: "host_node_id");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_instances_last_health_status",
                schema: "gateway",
                table: "gateway_instances",
                column: "last_health_status");

            migrationBuilder.AddForeignKey(
                name: "fk_gateway_agents_gateway_instances_instance_id",
                schema: "gateway",
                table: "gateway_agents",
                column: "instance_id",
                principalSchema: "gateway",
                principalTable: "gateway_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // 回填：每个未删除部署一个 default 实例，保留旧 AdminUrl/DataPlaneUrl 的投影。
            migrationBuilder.Sql("""
                INSERT INTO gateway.gateway_instances (
                    id, deployment_id, name, role, enabled, agent_mode, host_node_id,
                    runtime_provider, runtime_resource_ref, runtime_config_hash,
                    stream_port_range_start, stream_port_range_end, stream_port_range_source,
                    observed_port_mappings, runtime_limits, apisix_version,
                    last_health_status, last_health_latency_ms, last_health_error, last_health_at,
                    observed_at, created_at, updated_at, deleted_at)
                SELECT gen_random_uuid(), d.id, 'default', 'primary', true,
                    CASE WHEN EXISTS (
                        SELECT 1 FROM gateway.gateway_agents a
                        WHERE a.deployment_id = d.id AND a.status = 'active')
                    THEN 'external' ELSE 'none' END,
                    d.host_node_id, NULL, NULL, NULL, NULL, NULL, NULL,
                    '[]'::jsonb, '{}'::jsonb, d.apisix_version,
                    d.last_health_status, d.last_health_latency_ms,
                    d.last_health_error, d.last_health_at,
                    NULL, d.created_at, d.updated_at, NULL
                FROM control.gateway_deployments d
                WHERE d.deleted_at IS NULL;
                """);

            // 每个部署只把一个代理绑定到 default 实例；其余旧代理保持未绑定，待 P3 处理。
            migrationBuilder.Sql("""
                UPDATE gateway.gateway_agents a
                SET instance_id = i.id
                FROM gateway.gateway_instances i
                WHERE i.deployment_id = a.deployment_id
                  AND i.name = 'default'
                  AND a.id = (
                      SELECT a2.id
                      FROM gateway.gateway_agents a2
                      WHERE a2.deployment_id = a.deployment_id
                      ORDER BY (a2.status = 'active') DESC,
                               a2.last_seen_at DESC NULLS LAST,
                               a2.created_at
                      LIMIT 1);
                """);

            // Admin 端点回填；解析失败的保留旧 AdminUrl，由选择器回退。
            migrationBuilder.Sql("""
                WITH parsed AS (
                    SELECT d.id AS deployment_id,
                           i.id AS instance_id,
                           regexp_match(
                               d.admin_url,
                               '^(https?)://(\[[0-9a-fA-F:]+\]|[^/:]+)(?::([0-9]+))?(/.*)?$'
                           ) AS parts
                    FROM control.gateway_deployments d
                    JOIN gateway.gateway_instances i
                      ON i.deployment_id = d.id AND i.name = 'default'
                    WHERE d.deleted_at IS NULL
                )
                INSERT INTO gateway.gateway_endpoints (
                    id, deployment_id, instance_id, role, scheme, host, port, path,
                    scope, source, tls_verify, credential_id, enabled,
                    created_at, updated_at, deleted_at)
                SELECT gen_random_uuid(), deployment_id, instance_id, 'admin',
                       parts[1], parts[2],
                       COALESCE(parts[3]::int,
                                CASE WHEN parts[1] = 'https' THEN 443 ELSE 80 END),
                       COALESCE(parts[4], ''),
                       'internal', 'legacy', true, NULL, true, now(), now(), NULL
                FROM parsed
                WHERE parts IS NOT NULL;
                """);

            // 业务访问端点回填。
            migrationBuilder.Sql("""
                WITH parsed AS (
                    SELECT d.id AS deployment_id,
                           i.id AS instance_id,
                           regexp_match(
                               d.data_plane_url,
                               '^(https?)://(\[[0-9a-fA-F:]+\]|[^/:]+)(?::([0-9]+))?(/.*)?$'
                           ) AS parts
                    FROM control.gateway_deployments d
                    JOIN gateway.gateway_instances i
                      ON i.deployment_id = d.id AND i.name = 'default'
                    WHERE d.deleted_at IS NULL
                      AND d.data_plane_url IS NOT NULL
                      AND btrim(d.data_plane_url) <> ''
                )
                INSERT INTO gateway.gateway_endpoints (
                    id, deployment_id, instance_id, role, scheme, host, port, path,
                    scope, source, tls_verify, credential_id, enabled,
                    created_at, updated_at, deleted_at)
                SELECT gen_random_uuid(), deployment_id, instance_id,
                       CASE WHEN parts[1] = 'https' THEN 'https' ELSE 'http' END,
                       parts[1], parts[2],
                       COALESCE(parts[3]::int,
                                CASE WHEN parts[1] = 'https' THEN 443 ELSE 80 END),
                       COALESCE(parts[4], ''),
                       'public', 'legacy', true, NULL, true, now(), now(), NULL
                FROM parsed
                WHERE parts IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_gateway_agents_gateway_instances_instance_id",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.DropTable(
                name: "gateway_endpoints",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "gateway_instances",
                schema: "gateway");

            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_admin_url",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropIndex(
                name: "ix_gateway_agents_instance_id",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.DropColumn(
                name: "instance_id",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_admin_url",
                schema: "control",
                table: "gateway_deployments",
                column: "admin_url",
                unique: true,
                filter: "deleted_at IS NULL");
        }
    }
}
