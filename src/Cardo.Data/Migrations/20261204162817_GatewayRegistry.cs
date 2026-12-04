using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class GatewayRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cardo_auth_version",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "certificate_push_enabled",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "managed");

            migrationBuilder.AddColumn<bool>(
                name: "cardo_auth_present",
                schema: "gateway",
                table: "deployment_capabilities",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_deployments_kind",
                schema: "control",
                table: "gateway_deployments",
                sql: "kind IN ('managed', 'external')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_deployments_kind",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "cardo_auth_version",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "certificate_push_enabled",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "cardo_auth_present",
                schema: "gateway",
                table: "deployment_capabilities");
        }
    }
}
