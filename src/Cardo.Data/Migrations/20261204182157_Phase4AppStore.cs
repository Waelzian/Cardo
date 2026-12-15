using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4AppStore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "app");

            // server.server_agents 由 Dapper 独占，不在 EF 模型中；迁移仍在这里演进 schema。
            migrationBuilder.AddColumn<bool>(
                name: "docker_available",
                schema: "server",
                table: "server_agents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "docker_version",
                schema: "server",
                table: "server_agents",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "docker_api_version",
                schema: "server",
                table: "server_agents",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "docker_os",
                schema: "server",
                table: "server_agents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "maintenance_mode",
                schema: "server",
                table: "servers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "deployment_operations",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_deployment_operations", x => x.id);
                    table.CheckConstraint("ck_app_deployment_operations_action", "action IN ('install', 'upgrade', 'reconfigure', 'rollback', 'start', 'stop', 'remove', 'check')");
                    table.CheckConstraint("ck_app_deployment_operations_status", "status IN ('pending_approval', 'queued', 'running', 'succeeded', 'failed', 'rejected')");
                });

            migrationBuilder.CreateTable(
                name: "deployment_steps",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    phase = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_deployment_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_deployment_steps_deployment_operations_operation_id",
                        column: x => x.operation_id,
                        principalSchema: "app",
                        principalTable: "deployment_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "deployment_ports",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    protocol = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    host_port = table.Column<int>(type: "integer", nullable: false),
                    container_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    port_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    container_port = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_deployment_ports", x => x.id);
                    table.CheckConstraint("ck_app_deployment_ports_protocol", "protocol IN ('tcp', 'udp')");
                });

            migrationBuilder.CreateTable(
                name: "deployment_revisions",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    package_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_template_json = table.Column<string>(type: "jsonb", nullable: false),
                    config_json = table.Column<string>(type: "jsonb", nullable: false),
                    secrets_ciphertext = table.Column<string>(type: "text", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_deployment_revisions", x => x.id);
                    table.CheckConstraint("ck_app_deployment_revisions_reason", "reason IN ('install', 'upgrade', 'reconfigure', 'rollback')");
                });

            migrationBuilder.CreateTable(
                name: "deployments",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    placement_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    placement_tags = table.Column<string>(type: "jsonb", nullable: false),
                    target_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    health = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_check_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_deployments", x => x.id);
                    table.CheckConstraint("ck_app_deployments_health", "health IN ('unknown', 'healthy', 'degraded', 'offline')");
                    table.CheckConstraint("ck_app_deployments_placement_mode", "placement_mode IN ('node', 'labels')");
                    table.CheckConstraint("ck_app_deployments_status", "status IN ('pending_approval', 'deploying', 'running', 'stopped', 'failed', 'removing', 'removed')");
                    table.ForeignKey(
                        name: "fk_deployments_servers_node_id",
                        column: x => x.node_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "package_versions",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    manifest_json = table.Column<string>(type: "jsonb", nullable: false),
                    manifest_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    signature = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    release_notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    published_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    published_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_package_versions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "packages",
                schema: "app",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    icon_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    system = table.Column<bool>(type: "boolean", nullable: false),
                    current_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_packages", x => x.id);
                    table.CheckConstraint("ck_app_packages_source", "source IN ('builtin', 'uploaded')");
                    table.ForeignKey(
                        name: "fk_packages_app_package_versions_current_version_id",
                        column: x => x.current_version_id,
                        principalSchema: "app",
                        principalTable: "package_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_operations_active",
                schema: "app",
                table: "deployment_operations",
                column: "deployment_id",
                unique: true,
                filter: "status IN ('pending_approval', 'queued', 'running')");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_operations_status_created",
                schema: "app",
                table: "deployment_operations",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_deployment_operations_revision_id",
                schema: "app",
                table: "deployment_operations",
                column: "revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_ports_deployment_id",
                schema: "app",
                table: "deployment_ports",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_ports_node_protocol_port",
                schema: "app",
                table: "deployment_ports",
                columns: new[] { "node_id", "protocol", "host_port" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_revisions_deployment_number",
                schema: "app",
                table: "deployment_revisions",
                columns: new[] { "deployment_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_revisions_package_version_id",
                schema: "app",
                table: "deployment_revisions",
                column: "package_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployment_steps_operation_sequence",
                schema: "app",
                table: "deployment_steps",
                columns: new[] { "operation_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_name",
                schema: "app",
                table: "deployments",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_node_id",
                schema: "app",
                table: "deployments",
                column: "node_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_package_id",
                schema: "app",
                table: "deployments",
                column: "package_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_status",
                schema: "app",
                table: "deployments",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_deployments_applied_revision_id",
                schema: "app",
                table: "deployments",
                column: "applied_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_deployments_target_revision_id",
                schema: "app",
                table: "deployments",
                column: "target_revision_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_package_versions_package_version",
                schema: "app",
                table: "package_versions",
                columns: new[] { "package_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_package_versions_published_at",
                schema: "app",
                table: "package_versions",
                column: "published_at");

            migrationBuilder.CreateIndex(
                name: "ix_app_packages_current_version_id",
                schema: "app",
                table: "packages",
                column: "current_version_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_packages_slug",
                schema: "app",
                table: "packages",
                column: "slug",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_deployment_operations_deployments_deployment_id",
                schema: "app",
                table: "deployment_operations",
                column: "deployment_id",
                principalSchema: "app",
                principalTable: "deployments",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_deployment_ports_deployments_deployment_id",
                schema: "app",
                table: "deployment_ports",
                column: "deployment_id",
                principalSchema: "app",
                principalTable: "deployments",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_deployment_revisions_app_package_versions_package_version_id",
                schema: "app",
                table: "deployment_revisions",
                column: "package_version_id",
                principalSchema: "app",
                principalTable: "package_versions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_deployment_revisions_deployments_deployment_id",
                schema: "app",
                table: "deployment_revisions",
                column: "deployment_id",
                principalSchema: "app",
                principalTable: "deployments",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_deployments_app_packages_package_id",
                schema: "app",
                table: "deployments",
                column: "package_id",
                principalSchema: "app",
                principalTable: "packages",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_package_versions_packages_package_id",
                schema: "app",
                table: "package_versions",
                column: "package_id",
                principalSchema: "app",
                principalTable: "packages",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "docker_available",
                schema: "server",
                table: "server_agents");

            migrationBuilder.DropColumn(
                name: "docker_version",
                schema: "server",
                table: "server_agents");

            migrationBuilder.DropColumn(
                name: "docker_api_version",
                schema: "server",
                table: "server_agents");

            migrationBuilder.DropColumn(
                name: "docker_os",
                schema: "server",
                table: "server_agents");

            migrationBuilder.DropForeignKey(
                name: "fk_packages_app_package_versions_current_version_id",
                schema: "app",
                table: "packages");

            migrationBuilder.DropTable(
                name: "deployment_ports",
                schema: "app");

            migrationBuilder.DropTable(
                name: "deployment_revisions",
                schema: "app");

            migrationBuilder.DropTable(
                name: "deployment_steps",
                schema: "app");

            migrationBuilder.DropTable(
                name: "deployment_operations",
                schema: "app");

            migrationBuilder.DropTable(
                name: "deployments",
                schema: "app");

            migrationBuilder.DropTable(
                name: "package_versions",
                schema: "app");

            migrationBuilder.DropTable(
                name: "packages",
                schema: "app");

            migrationBuilder.DropColumn(
                name: "maintenance_mode",
                schema: "server",
                table: "servers");
        }
    }
}
