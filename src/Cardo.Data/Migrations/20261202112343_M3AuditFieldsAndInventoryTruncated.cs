using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3AuditFieldsAndInventoryTruncated : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "actor_type",
                schema: "platform",
                table: "audit_events",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "after_hash",
                schema: "platform",
                table: "audit_events",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "before_hash",
                schema: "platform",
                table: "audit_events",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "request_id",
                schema: "platform",
                table: "audit_events",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "result",
                schema: "platform",
                table: "audit_events",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "user_agent",
                schema: "platform",
                table: "audit_events",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE platform.audit_events SET actor_type = 'user' WHERE actor_type = '';
                UPDATE platform.audit_events SET result = 'success' WHERE result = '';
                ALTER TABLE server.server_inventory_snapshots
                    ADD COLUMN IF NOT EXISTS truncated boolean NOT NULL DEFAULT false;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "actor_type",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "after_hash",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "before_hash",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "request_id",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "result",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.DropColumn(
                name: "user_agent",
                schema: "platform",
                table: "audit_events");

            migrationBuilder.Sql(
                "ALTER TABLE server.server_inventory_snapshots DROP COLUMN IF EXISTS truncated;");
        }
    }
}
