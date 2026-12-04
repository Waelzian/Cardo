using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class PanelAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "break_glass_credentials",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_break_glass_credentials", x => x.id);
                    table.CheckConstraint("ck_break_glass_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "panel_sessions",
                schema: "control",
                columns: table => new
                {
                    sid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    access_token_protected = table.Column<string>(type: "text", nullable: false),
                    refresh_token_protected = table.Column<string>(type: "text", nullable: true),
                    id_token_protected = table.Column<string>(type: "text", nullable: true),
                    scope = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    access_token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    refresh_token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    auth_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    elevated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    amr = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    break_glass = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    absolute_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_panel_sessions", x => x.sid);
                });

            migrationBuilder.CreateIndex(
                name: "ix_panel_sessions_expires_at",
                schema: "control",
                table: "panel_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_panel_sessions_revoked_at",
                schema: "control",
                table: "panel_sessions",
                column: "revoked_at");

            migrationBuilder.CreateIndex(
                name: "ix_panel_sessions_user_id",
                schema: "control",
                table: "panel_sessions",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "break_glass_credentials",
                schema: "control");

            migrationBuilder.DropTable(
                name: "panel_sessions",
                schema: "control");
        }
    }
}
