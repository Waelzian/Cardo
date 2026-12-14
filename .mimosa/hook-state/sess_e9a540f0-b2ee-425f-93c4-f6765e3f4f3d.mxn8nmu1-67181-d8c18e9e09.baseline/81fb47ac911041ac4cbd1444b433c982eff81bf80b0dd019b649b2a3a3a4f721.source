using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2IdentityModesAndPluginCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_certificates_status",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.AddColumn<string>(
                name: "identity_mode",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "cardo");

            migrationBuilder.AddColumn<bool>(
                name: "unsafe_plugins_enabled",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "sync_release_id",
                schema: "gateway",
                table: "certificates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "plugin_overrides",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plugin_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    positions = table.Column<List<string>>(type: "text[]", nullable: true),
                    ui_schema = table.Column<string>(type: "jsonb", nullable: true),
                    encrypt_fields = table.Column<List<string>>(type: "text[]", nullable: false),
                    trusted = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_overrides", x => new { x.deployment_id, x.plugin_name });
                    table.ForeignKey(
                        name: "fk_plugin_overrides_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plugin_packs",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    schema = table.Column<string>(type: "jsonb", nullable: false),
                    metadata_schema = table.Column<string>(type: "jsonb", nullable: true),
                    ui_schema = table.Column<string>(type: "jsonb", nullable: true),
                    positions = table.Column<List<string>>(type: "text[]", nullable: false),
                    encrypt_fields = table.Column<List<string>>(type: "text[]", nullable: false),
                    version_range = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    docs_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_packs", x => x.id);
                    table.CheckConstraint("ck_plugin_packs_source", "source IN ('manual', 'detected', 'builtin')");
                    table.CheckConstraint("ck_plugin_packs_status", "status IN ('active', 'disabled')");
                });

            migrationBuilder.CreateTable(
                name: "unsafe_plugin_requests",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unsafe_plugin_requests", x => x.id);
                    table.CheckConstraint("ck_unsafe_plugin_requests_status", "status IN ('pending', 'approved', 'rejected', 'expired')");
                    table.ForeignKey(
                        name: "fk_unsafe_plugin_requests_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_deployments_identity_mode",
                schema: "control",
                table: "gateway_deployments",
                sql: "identity_mode IN ('cardo', 'native', 'hybrid')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_certificates_status",
                schema: "gateway",
                table: "certificates",
                sql: "status IN ('pending', 'issuing', 'sync_pending', 'issued', 'failed', 'expiring', 'expired', 'sync_failed')");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_overrides_deployment_id",
                schema: "gateway",
                table: "plugin_overrides",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_packs_name",
                schema: "control",
                table: "plugin_packs",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plugin_packs_status",
                schema: "control",
                table: "plugin_packs",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_unsafe_plugin_requests_deployment_id_status",
                schema: "gateway",
                table: "unsafe_plugin_requests",
                columns: new[] { "deployment_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_unsafe_plugin_requests_requested_at",
                schema: "gateway",
                table: "unsafe_plugin_requests",
                column: "requested_at");

            // SEC-11：历史空映射统一改为显式“任意方法免 Scope”；空映射此后在编译/边缘均拒绝。
            migrationBuilder.Sql(
                "UPDATE gateway.route_policies SET method_scopes = '{\"*\": []}'::jsonb "
                + "WHERE protection = 'bearer' AND method_scopes = '{}'::jsonb;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plugin_overrides",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_packs",
                schema: "control");

            migrationBuilder.DropTable(
                name: "unsafe_plugin_requests",
                schema: "gateway");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_deployments_identity_mode",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_certificates_status",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropColumn(
                name: "identity_mode",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "unsafe_plugins_enabled",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "sync_release_id",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.AddCheckConstraint(
                name: "ck_certificates_status",
                schema: "gateway",
                table: "certificates",
                sql: "status IN ('pending', 'issuing', 'issued', 'failed', 'expiring', 'expired', 'sync_failed')");
        }
    }
}
