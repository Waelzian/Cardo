using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase5ApisixManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "created_by_name",
                schema: "gateway",
                table: "releases",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "previous_admin_key_fingerprint",
                schema: "control",
                table: "deployment_credentials",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "previous_viewer_key_fingerprint",
                schema: "control",
                table: "deployment_credentials",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rotated_at",
                schema: "control",
                table: "deployment_credentials",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "deployment_capabilities",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    apisix_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    http_plugins = table.Column<string>(type: "jsonb", nullable: false),
                    stream_plugins = table.Column<string>(type: "jsonb", nullable: false),
                    http_plugin_count = table.Column<int>(type: "integer", nullable: false),
                    stream_plugin_count = table.Column<int>(type: "integer", nullable: false),
                    stream_supported = table.Column<bool>(type: "boolean", nullable: true),
                    control_api_supported = table.Column<bool>(type: "boolean", nullable: true),
                    catalog_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    warnings = table.Column<string>(type: "jsonb", nullable: false),
                    probed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deployment_capabilities", x => x.deployment_id);
                    table.ForeignKey(
                        name: "fk_deployment_capabilities_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "drift_dispositions",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    item_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    observed_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drift_dispositions", x => x.id);
                    table.CheckConstraint("ck_drift_dispositions_action", "action IN ('accept', 'ignore')");
                    table.ForeignKey(
                        name: "fk_drift_dispositions_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_drift_dispositions_deployment_id_expires_at",
                schema: "gateway",
                table: "drift_dispositions",
                columns: new[] { "deployment_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_drift_dispositions_deployment_id_kind_resource_id_observed_",
                schema: "gateway",
                table: "drift_dispositions",
                columns: new[] { "deployment_id", "kind", "resource_id", "observed_hash", "action" },
                unique: true,
                filter: "revoked_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deployment_capabilities",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "drift_dispositions",
                schema: "gateway");

            migrationBuilder.DropColumn(
                name: "created_by_name",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "previous_admin_key_fingerprint",
                schema: "control",
                table: "deployment_credentials");

            migrationBuilder.DropColumn(
                name: "previous_viewer_key_fingerprint",
                schema: "control",
                table: "deployment_credentials");

            migrationBuilder.DropColumn(
                name: "rotated_at",
                schema: "control",
                table: "deployment_credentials");
        }
    }
}
