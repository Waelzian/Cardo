using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class ServerOpsBatch3ContainerWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_app_packages_source",
                schema: "app",
                table: "packages");

            migrationBuilder.AddColumn<string>(
                name: "container_id",
                schema: "server",
                table: "terminal_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "container_user",
                schema: "server",
                table: "terminal_sessions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source_id",
                schema: "gateway",
                table: "routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source_type",
                schema: "gateway",
                table: "routes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_routes_source",
                schema: "gateway",
                table: "routes",
                columns: new[] { "source_type", "source_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_app_packages_source",
                schema: "app",
                table: "packages",
                sql: "source IN ('builtin', 'uploaded', 'freeform')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_gateway_routes_source",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_app_packages_source",
                schema: "app",
                table: "packages");

            migrationBuilder.DropColumn(
                name: "container_id",
                schema: "server",
                table: "terminal_sessions");

            migrationBuilder.DropColumn(
                name: "container_user",
                schema: "server",
                table: "terminal_sessions");

            migrationBuilder.DropColumn(
                name: "source_id",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "source_type",
                schema: "gateway",
                table: "routes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_app_packages_source",
                schema: "app",
                table: "packages",
                sql: "source IN ('builtin', 'uploaded')");
        }
    }
}
