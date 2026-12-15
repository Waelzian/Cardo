using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase5Observability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "auto_reconcile_cooldown_minutes",
                schema: "control",
                table: "gateway_deployments",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<bool>(
                name: "auto_reconcile_enabled",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_auto_reconcile_at",
                schema: "control",
                table: "gateway_deployments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "metric_rollups",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bucket_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requests = table.Column<long>(type: "bigint", nullable: false),
                    allowed = table.Column<long>(type: "bigint", nullable: false),
                    denied = table.Column<long>(type: "bigint", nullable: false),
                    redis_unavailable = table.Column<long>(type: "bigint", nullable: false),
                    idp_unavailable = table.Column<long>(type: "bigint", nullable: false),
                    refresh_ok = table.Column<long>(type: "bigint", nullable: false),
                    refresh_fail = table.Column<long>(type: "bigint", nullable: false),
                    refresh_locked = table.Column<long>(type: "bigint", nullable: false),
                    breaker_open = table.Column<long>(type: "bigint", nullable: false),
                    mapping_write_failed = table.Column<long>(type: "bigint", nullable: false),
                    reason_counts = table.Column<string>(type: "jsonb", nullable: false),
                    scrape_ok = table.Column<bool>(type: "boolean", nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_metric_rollups", x => new { x.deployment_id, x.bucket_at });
                });

            migrationBuilder.CreateTable(
                name: "observability_alerts",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    subject_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    subject_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    subject_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    summary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    detail = table.Column<string>(type: "jsonb", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notify_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_observability_alerts", x => x.id);
                    table.CheckConstraint("ck_platform_alert_events_severity", "severity IN ('info', 'warning', 'critical')");
                    table.CheckConstraint("ck_platform_alert_events_state", "state IN ('firing', 'resolved')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_metric_rollups_bucket_at_deployment_id",
                schema: "gateway",
                table: "metric_rollups",
                columns: new[] { "bucket_at", "deployment_id" });

            migrationBuilder.CreateIndex(
                name: "ix_observability_alerts_kind_subject_type_subject_id",
                schema: "platform",
                table: "observability_alerts",
                columns: new[] { "kind", "subject_type", "subject_id" },
                unique: true,
                filter: "state = 'firing'");

            migrationBuilder.CreateIndex(
                name: "ix_observability_alerts_started_at",
                schema: "platform",
                table: "observability_alerts",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "ix_observability_alerts_state_severity_started_at",
                schema: "platform",
                table: "observability_alerts",
                columns: new[] { "state", "severity", "started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "metric_rollups",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "observability_alerts",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "auto_reconcile_cooldown_minutes",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "auto_reconcile_enabled",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "last_auto_reconcile_at",
                schema: "control",
                table: "gateway_deployments");
        }
    }
}
