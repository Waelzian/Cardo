using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayBusinessModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "deployment_id",
                schema: "gateway",
                table: "route_policies",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    resource_identifier = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                    table.ForeignKey(
                        name: "fk_applications_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "upstream_clusters",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    scheme = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    lb_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pass_host = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    upstream_host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    connect_timeout = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    send_timeout = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    read_timeout = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    retries = table.Column<int>(type: "integer", nullable: false),
                    health_check_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    health_check_path = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    health_check_interval = table.Column<int>(type: "integer", nullable: false),
                    health_check_timeout = table.Column<int>(type: "integer", nullable: false),
                    health_check_healthy = table.Column<int>(type: "integer", nullable: false),
                    health_check_unhealthy = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_upstream_clusters", x => x.id);
                    table.CheckConstraint("ck_upstream_clusters_lb_type", "lb_type IN ('roundrobin', 'least_conn')");
                    table.ForeignKey(
                        name: "fk_upstream_clusters_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "destinations",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cluster_id = table.Column<Guid>(type: "uuid", nullable: false),
                    host = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    port = table.Column<int>(type: "integer", nullable: false),
                    weight = table.Column<int>(type: "integer", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_destinations", x => x.id);
                    table.CheckConstraint("ck_destinations_port", "port BETWEEN 1 AND 65535");
                    table.CheckConstraint("ck_destinations_weight", "weight BETWEEN 1 AND 1000");
                    table.ForeignKey(
                        name: "fk_destinations_gateway_upstream_clusters_cluster_id",
                        column: x => x.cluster_id,
                        principalSchema: "gateway",
                        principalTable: "upstream_clusters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "routes",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    hosts = table.Column<List<string>>(type: "text[]", nullable: false),
                    path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    path_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    methods = table.Column<List<string>>(type: "text[]", nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    protection = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    required_scopes = table.Column<List<string>>(type: "text[]", nullable: false),
                    upstream_cluster_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plugins = table.Column<string>(type: "jsonb", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_routes", x => x.id);
                    table.CheckConstraint("ck_routes_path_type", "path_type IN ('exact', 'prefix')");
                    table.CheckConstraint("ck_routes_protection", "protection IN ('bearer', 'public')");
                    table.ForeignKey(
                        name: "fk_routes_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "gateway",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_routes_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_routes_gateway_upstream_clusters_upstream_cluster_id",
                        column: x => x.upstream_cluster_id,
                        principalSchema: "gateway",
                        principalTable: "upstream_clusters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_route_policies_deployment_id",
                schema: "gateway",
                table: "route_policies",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_deployment_id",
                schema: "gateway",
                table: "applications",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_deployment_id_name",
                schema: "gateway",
                table: "applications",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_destinations_cluster_id_host_port",
                schema: "gateway",
                table: "destinations",
                columns: new[] { "cluster_id", "host", "port" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_routes_application_id_name",
                schema: "gateway",
                table: "routes",
                columns: new[] { "application_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_routes_deployment_id_enabled",
                schema: "gateway",
                table: "routes",
                columns: new[] { "deployment_id", "enabled" });

            migrationBuilder.CreateIndex(
                name: "ix_routes_upstream_cluster_id",
                schema: "gateway",
                table: "routes",
                column: "upstream_cluster_id");

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_deployment_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_deployment_id_name",
                schema: "gateway",
                table: "upstream_clusters",
                columns: new[] { "deployment_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "destinations",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "routes",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "upstream_clusters",
                schema: "gateway");

            migrationBuilder.DropIndex(
                name: "ix_route_policies_deployment_id",
                schema: "gateway",
                table: "route_policies");

            migrationBuilder.DropColumn(
                name: "deployment_id",
                schema: "gateway",
                table: "route_policies");
        }
    }
}
