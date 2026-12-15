using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayMapCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "latitude",
                schema: "control",
                table: "gateway_deployments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                schema: "control",
                table: "gateway_deployments",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "region_label",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "latitude",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "longitude",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "region_label",
                schema: "control",
                table: "gateway_deployments");
        }
    }
}
