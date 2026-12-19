using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveProjectsAndEnvironments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 合并到平台作用域前解决跨环境同名冲突，后续全局唯一索引才可建立。
            migrationBuilder.Sql("""
                UPDATE app.deployments d
                SET name = left(d.name, 185) || '-' || right(replace(d.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY name ORDER BY created_at, id) AS rn
                    FROM app.deployments
                    WHERE deleted_at IS NULL
                ) r
                WHERE d.id = r.id AND r.rn > 1;

                UPDATE control.certificates c
                SET name = left(c.name, 80) || '-' || right(replace(c.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY name ORDER BY created_at, id) AS rn
                    FROM control.certificates
                ) r
                WHERE c.id = r.id AND r.rn > 1;

                UPDATE platform.alert_notification_channels c
                SET name = left(c.name, 80) || '-' || right(replace(c.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY name ORDER BY created_at_utc, id) AS rn
                    FROM platform.alert_notification_channels
                ) r
                WHERE c.id = r.id AND r.rn > 1;

                UPDATE gateway.applications a
                SET name = left(a.name, 80) || '-' || right(replace(a.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY deployment_id, name ORDER BY id) AS rn
                    FROM gateway.applications
                ) r
                WHERE a.id = r.id AND r.rn > 1;

                UPDATE gateway.upstream_clusters c
                SET name = left(c.name, 80) || '-' || right(replace(c.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY deployment_id, name ORDER BY id) AS rn
                    FROM gateway.upstream_clusters
                ) r
                WHERE c.id = r.id AND r.rn > 1;

                UPDATE gateway.consumers c
                SET username = left(c.username, 45) || '-' || right(replace(c.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY deployment_id, username ORDER BY id) AS rn
                    FROM gateway.consumers
                ) r
                WHERE c.id = r.id AND r.rn > 1;

                UPDATE gateway.consumer_groups g
                SET name = left(g.name, 80) || '-' || right(replace(g.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY deployment_id, name ORDER BY id) AS rn
                    FROM gateway.consumer_groups
                ) r
                WHERE g.id = r.id AND r.rn > 1;

                UPDATE gateway.certificate_bindings b
                SET name = left(b.name, 80) || '-' || right(replace(b.id::text, '-', ''), 12)
                FROM (
                    SELECT id, row_number() OVER (PARTITION BY deployment_id, name ORDER BY created_at, id) AS rn
                    FROM gateway.certificate_bindings
                ) r
                WHERE b.id = r.id AND b.rn > 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_alert_events_environments_environment_id",
                schema: "platform",
                table: "alert_events");

            migrationBuilder.DropForeignKey(
                name: "fk_alert_notification_channels_environments_environment_id",
                schema: "platform",
                table: "alert_notification_channels");

            migrationBuilder.DropForeignKey(
                name: "fk_alert_rules_environments_environment_id",
                schema: "platform",
                table: "alert_rules");

            migrationBuilder.DropForeignKey(
                name: "fk_applications_environments_environment_id",
                schema: "gateway",
                table: "applications");

            migrationBuilder.DropForeignKey(
                name: "fk_certificate_bindings_environments_environment_id",
                schema: "gateway",
                table: "certificate_bindings");

            migrationBuilder.DropForeignKey(
                name: "fk_certificate_orders_environments_environment_id",
                schema: "control",
                table: "certificate_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_certificates_environments_environment_id",
                schema: "control",
                table: "certificates");

            migrationBuilder.DropForeignKey(
                name: "fk_consumer_groups_environments_environment_id",
                schema: "gateway",
                table: "consumer_groups");

            migrationBuilder.DropForeignKey(
                name: "fk_consumers_environments_environment_id",
                schema: "gateway",
                table: "consumers");

            migrationBuilder.DropForeignKey(
                name: "fk_deployments_environments_environment_id",
                schema: "app",
                table: "deployments");

            migrationBuilder.DropForeignKey(
                name: "fk_destinations_environments_environment_id",
                schema: "gateway",
                table: "destinations");

            migrationBuilder.DropForeignKey(
                name: "fk_releases_environments_scope_environment_id",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropForeignKey(
                name: "fk_route_policies_environments_environment_id",
                schema: "gateway",
                table: "route_policies");

            migrationBuilder.DropForeignKey(
                name: "fk_routes_environments_environment_id",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropForeignKey(
                name: "fk_upstream_clusters_environments_environment_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropTable(
                name: "environment_grants",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "environment_grants",
                schema: "server");

            migrationBuilder.DropTable(
                name: "environment_memberships",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "environments",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "platform");

            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_environment_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_environment_id_deployment_id_name",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropIndex(
                name: "ix_routes_environment_id",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropIndex(
                name: "ix_route_policies_environment_id",
                schema: "gateway",
                table: "route_policies");

            migrationBuilder.DropIndex(
                name: "ix_releases_scope_environment_id",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropIndex(
                name: "ix_destinations_environment_id",
                schema: "gateway",
                table: "destinations");

            migrationBuilder.DropIndex(
                name: "ix_app_deployments_environment_id",
                schema: "app",
                table: "deployments");

            migrationBuilder.DropIndex(
                name: "ix_app_deployments_environment_name",
                schema: "app",
                table: "deployments");

            migrationBuilder.DropIndex(
                name: "ix_consumers_environment_id",
                schema: "gateway",
                table: "consumers");

            migrationBuilder.DropIndex(
                name: "ix_consumers_environment_id_deployment_id_username",
                schema: "gateway",
                table: "consumers");

            migrationBuilder.DropIndex(
                name: "ix_consumer_groups_environment_id",
                schema: "gateway",
                table: "consumer_groups");

            migrationBuilder.DropIndex(
                name: "ix_consumer_groups_environment_id_deployment_id_name",
                schema: "gateway",
                table: "consumer_groups");

            migrationBuilder.DropIndex(
                name: "ix_certificates_environment_id",
                schema: "control",
                table: "certificates");

            migrationBuilder.DropIndex(
                name: "ix_certificates_environment_id_name",
                schema: "control",
                table: "certificates");

            migrationBuilder.DropIndex(
                name: "ix_certificate_orders_environment_id",
                schema: "control",
                table: "certificate_orders");

            migrationBuilder.DropIndex(
                name: "ix_certificate_bindings_environment_id",
                schema: "gateway",
                table: "certificate_bindings");

            migrationBuilder.DropIndex(
                name: "ix_certificate_bindings_environment_id_deployment_id_name",
                schema: "gateway",
                table: "certificate_bindings");

            migrationBuilder.DropIndex(
                name: "ix_applications_environment_id",
                schema: "gateway",
                table: "applications");

            migrationBuilder.DropIndex(
                name: "ix_applications_environment_id_deployment_id_name",
                schema: "gateway",
                table: "applications");

            migrationBuilder.DropIndex(
                name: "ix_alert_rules_environment_id",
                schema: "platform",
                table: "alert_rules");

            migrationBuilder.DropIndex(
                name: "ix_alert_notification_channels_environment_id",
                schema: "platform",
                table: "alert_notification_channels");

            migrationBuilder.DropIndex(
                name: "ix_alert_notification_channels_environment_id_name",
                schema: "platform",
                table: "alert_notification_channels");

            migrationBuilder.DropIndex(
                name: "ix_alert_events_environment_id",
                schema: "platform",
                table: "alert_events");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "route_policies");

            migrationBuilder.DropColumn(
                name: "scope_environment_id",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "destinations");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "app",
                table: "deployments");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "consumers");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "consumer_groups");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "control",
                table: "certificates");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "control",
                table: "certificate_orders");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "certificate_bindings");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "gateway",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "platform",
                table: "alert_rules");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "platform",
                table: "alert_notification_channels");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "platform",
                table: "alert_events");

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_deployment_id_name",
                schema: "gateway",
                table: "upstream_clusters",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_name",
                schema: "app",
                table: "deployments",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_consumers_deployment_id_username",
                schema: "gateway",
                table: "consumers",
                columns: new[] { "deployment_id", "username" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consumer_groups_deployment_id_name",
                schema: "gateway",
                table: "consumer_groups",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificates_name",
                schema: "control",
                table: "certificates",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_deployment_id_name",
                schema: "gateway",
                table: "certificate_bindings",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_applications_deployment_id_name",
                schema: "gateway",
                table: "applications",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_alert_notification_channels_name",
                schema: "platform",
                table: "alert_notification_channels",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_deployment_id_name",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropIndex(
                name: "ix_app_deployments_name",
                schema: "app",
                table: "deployments");

            migrationBuilder.DropIndex(
                name: "ix_consumers_deployment_id_username",
                schema: "gateway",
                table: "consumers");

            migrationBuilder.DropIndex(
                name: "ix_consumer_groups_deployment_id_name",
                schema: "gateway",
                table: "consumer_groups");

            migrationBuilder.DropIndex(
                name: "ix_certificates_name",
                schema: "control",
                table: "certificates");

            migrationBuilder.DropIndex(
                name: "ix_certificate_bindings_deployment_id_name",
                schema: "gateway",
                table: "certificate_bindings");

            migrationBuilder.DropIndex(
                name: "ix_applications_deployment_id_name",
                schema: "gateway",
                table: "applications");

            migrationBuilder.DropIndex(
                name: "ix_alert_notification_channels_name",
                schema: "platform",
                table: "alert_notification_channels");

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "upstream_clusters",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "routes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "route_policies",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "scope_environment_id",
                schema: "gateway",
                table: "releases",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "destinations",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "app",
                table: "deployments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "consumers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "consumer_groups",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "control",
                table: "certificates",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "control",
                table: "certificate_orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "certificate_bindings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "gateway",
                table: "applications",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "platform",
                table: "alert_rules",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "platform",
                table: "alert_notification_channels",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "platform",
                table: "alert_events",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000001"));

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "environments",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    require_approval_for_deploy = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    require_mfa_for_release = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_environments", x => x.id);
                    table.CheckConstraint("ck_environments_tier", "tier IN ('development', 'staging', 'production')");
                    table.ForeignKey(
                        name: "fk_environments_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "platform",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "platform",
                table: "projects",
                columns: ["id", "slug", "name", "description", "is_default", "created_at_utc", "updated_at_utc"],
                columnTypes: ["uuid", "character varying(64)", "character varying(100)", "character varying(500)", "boolean", "timestamp with time zone", "timestamp with time zone"],
                values: [new Guid("00000000-0000-0000-0000-000000000001"), "default", "Default", "默认项目空间，承接平台存量资源。", true, new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero)]);
            migrationBuilder.InsertData(
                schema: "platform",
                table: "environments",
                columns: ["id", "project_id", "slug", "name", "tier", "description", "is_default", "created_at_utc", "updated_at_utc"],
                columnTypes: ["uuid", "uuid", "character varying(64)", "character varying(100)", "character varying(16)", "character varying(500)", "boolean", "timestamp with time zone", "timestamp with time zone"],
                values: [new Guid("00000000-0000-0000-0000-000000000001"), new Guid("00000000-0000-0000-0000-000000000001"), "default", "Default", "production", "默认运行环境。", true, new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero)]);

            migrationBuilder.CreateTable(
                name: "environment_grants",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allow_native_resources = table.Column<bool>(type: "boolean", nullable: false),
                    allow_stream_routes = table.Column<bool>(type: "boolean", nullable: false),
                    allowed_hostnames = table.Column<List<string>>(type: "text[]", nullable: false),
                    allowed_path_prefixes = table.Column<List<string>>(type: "text[]", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_environment_grants", x => x.id);
                    table.ForeignKey(
                        name: "fk_environment_grants_environments_environment_id",
                        column: x => x.environment_id,
                        principalSchema: "platform",
                        principalTable: "environments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_environment_grants_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "environment_grants",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    node_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allow_host_network = table.Column<bool>(type: "boolean", nullable: false),
                    allow_process_apps = table.Column<bool>(type: "boolean", nullable: false),
                    allowed_bind_paths = table.Column<List<string>>(type: "text[]", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    max_cpu_cores = table.Column<double>(type: "double precision", nullable: true),
                    max_deployments = table.Column<int>(type: "integer", nullable: true),
                    max_memory_bytes = table.Column<long>(type: "bigint", nullable: true),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_server_environment_grants", x => x.id);
                    table.ForeignKey(
                        name: "fk_server_environment_grants_environments_environment_id",
                        column: x => x.environment_id,
                        principalSchema: "platform",
                        principalTable: "environments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_server_environment_grants_servers_node_id",
                        column: x => x.node_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "environment_memberships",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_environment_memberships", x => x.id);
                    table.CheckConstraint("ck_environment_memberships_role", "role IN ('admin', 'operator', 'viewer')");
                    table.ForeignKey(
                        name: "fk_environment_memberships_environments_environment_id",
                        column: x => x.environment_id,
                        principalSchema: "platform",
                        principalTable: "environments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_environment_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_environment_id_deployment_id_name",
                schema: "gateway",
                table: "upstream_clusters",
                columns: new[] { "environment_id", "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_routes_environment_id",
                schema: "gateway",
                table: "routes",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_route_policies_environment_id",
                schema: "gateway",
                table: "route_policies",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_releases_scope_environment_id",
                schema: "gateway",
                table: "releases",
                column: "scope_environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_destinations_environment_id",
                schema: "gateway",
                table: "destinations",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_environment_id",
                schema: "app",
                table: "deployments",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_app_deployments_environment_name",
                schema: "app",
                table: "deployments",
                columns: new[] { "environment_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_consumers_environment_id",
                schema: "gateway",
                table: "consumers",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_consumers_environment_id_deployment_id_username",
                schema: "gateway",
                table: "consumers",
                columns: new[] { "environment_id", "deployment_id", "username" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consumer_groups_environment_id",
                schema: "gateway",
                table: "consumer_groups",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_consumer_groups_environment_id_deployment_id_name",
                schema: "gateway",
                table: "consumer_groups",
                columns: new[] { "environment_id", "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificates_environment_id",
                schema: "control",
                table: "certificates",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificates_environment_id_name",
                schema: "control",
                table: "certificates",
                columns: new[] { "environment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificate_orders_environment_id",
                schema: "control",
                table: "certificate_orders",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_environment_id",
                schema: "gateway",
                table: "certificate_bindings",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_environment_id_deployment_id_name",
                schema: "gateway",
                table: "certificate_bindings",
                columns: new[] { "environment_id", "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_applications_environment_id",
                schema: "gateway",
                table: "applications",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_environment_id_deployment_id_name",
                schema: "gateway",
                table: "applications",
                columns: new[] { "environment_id", "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_alert_rules_environment_id",
                schema: "platform",
                table: "alert_rules",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_alert_notification_channels_environment_id",
                schema: "platform",
                table: "alert_notification_channels",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_alert_notification_channels_environment_id_name",
                schema: "platform",
                table: "alert_notification_channels",
                columns: new[] { "environment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_environment_id",
                schema: "platform",
                table: "alert_events",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_environment_grants_deployment_id_environment_id",
                schema: "gateway",
                table: "environment_grants",
                columns: new[] { "deployment_id", "environment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_environment_grants_environment_id",
                schema: "gateway",
                table: "environment_grants",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_server_environment_grants_environment_id",
                schema: "server",
                table: "environment_grants",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_server_environment_grants_node_id_environment_id",
                schema: "server",
                table: "environment_grants",
                columns: new[] { "node_id", "environment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_environment_memberships_environment_id_user_id",
                schema: "platform",
                table: "environment_memberships",
                columns: new[] { "environment_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_environment_memberships_user_id",
                schema: "platform",
                table: "environment_memberships",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_environments_project_id_slug",
                schema: "platform",
                table: "environments",
                columns: new[] { "project_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_slug",
                schema: "platform",
                table: "projects",
                column: "slug",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_alert_events_environments_environment_id",
                schema: "platform",
                table: "alert_events",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_alert_notification_channels_environments_environment_id",
                schema: "platform",
                table: "alert_notification_channels",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_alert_rules_environments_environment_id",
                schema: "platform",
                table: "alert_rules",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_applications_environments_environment_id",
                schema: "gateway",
                table: "applications",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_certificate_bindings_environments_environment_id",
                schema: "gateway",
                table: "certificate_bindings",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_certificate_orders_environments_environment_id",
                schema: "control",
                table: "certificate_orders",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_certificates_environments_environment_id",
                schema: "control",
                table: "certificates",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_consumer_groups_environments_environment_id",
                schema: "gateway",
                table: "consumer_groups",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_consumers_environments_environment_id",
                schema: "gateway",
                table: "consumers",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_deployments_environments_environment_id",
                schema: "app",
                table: "deployments",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_destinations_environments_environment_id",
                schema: "gateway",
                table: "destinations",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_releases_environments_scope_environment_id",
                schema: "gateway",
                table: "releases",
                column: "scope_environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_route_policies_environments_environment_id",
                schema: "gateway",
                table: "route_policies",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_routes_environments_environment_id",
                schema: "gateway",
                table: "routes",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_upstream_clusters_environments_environment_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
