using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class UnsafePluginActorNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "approved_by_name",
                schema: "gateway",
                table: "unsafe_plugin_requests",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "requested_by_name",
                schema: "gateway",
                table: "unsafe_plugin_requests",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "approved_by_name",
                schema: "gateway",
                table: "unsafe_plugin_requests");

            migrationBuilder.DropColumn(
                name: "requested_by_name",
                schema: "gateway",
                table: "unsafe_plugin_requests");
        }
    }
}
