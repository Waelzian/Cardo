using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayRoutePolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gateway");

            migrationBuilder.CreateTable(
                name: "route_policies",
                schema: "gateway",
                columns: table => new
                {
                    route_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    protection = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resource_identifier = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    required_scopes = table.Column<string>(type: "text", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_policies", x => x.route_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_route_policies_enabled",
                schema: "gateway",
                table: "route_policies",
                column: "enabled");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "route_policies",
                schema: "gateway");
        }
    }
}
