using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase5Publish : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "publishes",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: true),
                    previous_version = table.Column<long>(type: "bigint", nullable: true),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    baseline_json = table.Column<string>(type: "jsonb", nullable: false),
                    diff_json = table.Column<string>(type: "jsonb", nullable: false),
                    validation_json = table.Column<string>(type: "jsonb", nullable: true),
                    change_count = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_publishes", x => x.id);
                    table.ForeignKey(
                        name: "fk_publishes_config_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalSchema: "gateway",
                        principalTable: "config_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_publishes_created_at",
                schema: "gateway",
                table: "publishes",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_publishes_snapshot_id",
                schema: "gateway",
                table: "publishes",
                column: "snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_publishes_status",
                schema: "gateway",
                table: "publishes",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_publishes_version",
                schema: "gateway",
                table: "publishes",
                column: "version");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "publishes",
                schema: "gateway");
        }
    }
}
