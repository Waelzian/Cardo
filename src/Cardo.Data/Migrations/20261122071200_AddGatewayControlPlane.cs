using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayControlPlane : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "control");

            migrationBuilder.CreateTable(
                name: "environments",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_environments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "gateway_deployments",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    admin_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    apisix_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    plugin_inventory_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_health_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    last_health_latency_ms = table.Column<int>(type: "integer", nullable: true),
                    last_health_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    last_health_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    target_release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_deployments", x => x.id);
                    table.CheckConstraint("ck_gateway_deployments_health", "last_health_status IN ('unknown', 'healthy', 'unreachable', 'unauthorized')");
                    table.ForeignKey(
                        name: "fk_gateway_deployments_control_environments_environment_id",
                        column: x => x.environment_id,
                        principalSchema: "control",
                        principalTable: "environments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deployment_credentials",
                schema: "control",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    admin_key_ciphertext = table.Column<string>(type: "text", nullable: false),
                    viewer_key_ciphertext = table.Column<string>(type: "text", nullable: false),
                    admin_key_fingerprint = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    viewer_key_fingerprint = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deployment_credentials", x => x.deployment_id);
                    table.ForeignKey(
                        name: "fk_deployment_credentials_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_environments_name",
                schema: "control",
                table: "environments",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_environments_sort_order",
                schema: "control",
                table: "environments",
                column: "sort_order");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_admin_url",
                schema: "control",
                table: "gateway_deployments",
                column: "admin_url",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_deleted_at",
                schema: "control",
                table: "gateway_deployments",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_environment_id_name",
                schema: "control",
                table: "gateway_deployments",
                columns: new[] { "environment_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_environment_id_sort_order",
                schema: "control",
                table: "gateway_deployments",
                columns: new[] { "environment_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deployment_credentials",
                schema: "control");

            migrationBuilder.DropTable(
                name: "gateway_deployments",
                schema: "control");

            migrationBuilder.DropTable(
                name: "environments",
                schema: "control");
        }
    }
}
