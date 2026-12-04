using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3Alerting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alert_rules",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    metric = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    comparator = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    threshold = table.Column<double>(type: "double precision", nullable: false),
                    duration_seconds = table.Column<int>(type: "integer", nullable: false),
                    scope_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scope_value = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    email_recipients = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    webhook_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    webhook_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    silence_minutes = table.Column<int>(type: "integer", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_rules", x => x.id);
                    table.CheckConstraint("ck_alert_rules_comparator", "comparator IN ('gt', 'ge', 'lt', 'le')");
                    table.CheckConstraint("ck_alert_rules_scope", "scope_mode IN ('all', 'server', 'tag')");
                });

            migrationBuilder.CreateTable(
                name: "alert_events",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    metric = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    comparator = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    threshold = table.Column<double>(type: "double precision", nullable: false),
                    observed_value = table.Column<double>(type: "double precision", nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_evaluated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notify_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_events", x => x.id);
                    table.CheckConstraint("ck_alert_events_state", "state IN ('firing', 'resolved')");
                    table.ForeignKey(
                        name: "fk_alert_events_alert_rules_rule_id",
                        column: x => x.rule_id,
                        principalSchema: "platform",
                        principalTable: "alert_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alert_events_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_open",
                schema: "platform",
                table: "alert_events",
                columns: new[] { "rule_id", "server_id" },
                unique: true,
                filter: "resolved_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_server_id",
                schema: "platform",
                table: "alert_events",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "ix_alert_events_started_at_id",
                schema: "platform",
                table: "alert_events",
                columns: new[] { "started_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_alert_rules_enabled",
                schema: "platform",
                table: "alert_rules",
                column: "enabled");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_events",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "alert_rules",
                schema: "platform");
        }
    }
}
