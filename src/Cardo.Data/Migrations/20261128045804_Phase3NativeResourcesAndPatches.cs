using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase3NativeResourcesAndPatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "native_resources_enabled",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "native_resources",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    body = table.Column<string>(type: "jsonb", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dependencies = table.Column<string>(type: "jsonb", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_native_resources", x => x.id);
                    table.CheckConstraint("ck_native_resources_kind", "kind IN ('service', 'plugin_config', 'proto')");
                    table.CheckConstraint("ck_native_resources_source", "source IN ('manual', 'imported')");
                    table.ForeignKey(
                        name: "fk_native_resources_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "resource_patches",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    patch = table.Column<string>(type: "jsonb", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_resource_patches", x => new { x.deployment_id, x.kind, x.resource_id });
                    table.ForeignKey(
                        name: "fk_resource_patches_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "native_resource_secrets",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    native_resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ciphertext = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_native_resource_secrets", x => x.id);
                    table.ForeignKey(
                        name: "fk_native_resource_secrets_native_resources_native_resource_id",
                        column: x => x.native_resource_id,
                        principalSchema: "gateway",
                        principalTable: "native_resources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_native_resource_secrets_native_resource_id_field_path",
                schema: "gateway",
                table: "native_resource_secrets",
                columns: new[] { "native_resource_id", "field_path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_native_resources_deployment_id_kind_resource_id",
                schema: "gateway",
                table: "native_resources",
                columns: new[] { "deployment_id", "kind", "resource_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_resource_patches_deployment_id",
                schema: "gateway",
                table: "resource_patches",
                column: "deployment_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "native_resource_secrets",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "resource_patches",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "native_resources",
                schema: "gateway");

            migrationBuilder.DropColumn(
                name: "native_resources_enabled",
                schema: "control",
                table: "gateway_deployments");
        }
    }
}
