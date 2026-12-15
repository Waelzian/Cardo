using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayReleasesAndReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "config_snapshots",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    baseline = table.Column<string>(type: "jsonb", nullable: false),
                    route_policies = table.Column<string>(type: "jsonb", nullable: false),
                    resource_count = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_config_snapshots", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "drift_reports",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    detected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    items = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drift_reports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "observed_resources",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    body = table.Column<string>(type: "jsonb", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    modified_index = table.Column<long>(type: "bigint", nullable: true),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_observed_resources", x => new { x.deployment_id, x.kind, x.resource_id });
                });

            migrationBuilder.CreateTable(
                name: "reconcile_runs",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error_summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    steps = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reconcile_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "releases",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    target_release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    previous_release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    change_count = table.Column<int>(type: "integer", nullable: false),
                    diff = table.Column<string>(type: "jsonb", nullable: false),
                    validation = table.Column<string>(type: "jsonb", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    failure_summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    executor_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_releases", x => x.id);
                    table.CheckConstraint("ck_releases_status", "status IN ('queued', 'applying', 'converged', 'rolled_back', 'blocked', 'inconsistent')");
                    table.ForeignKey(
                        name: "fk_releases_config_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalSchema: "gateway",
                        principalTable: "config_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "snapshot_resources",
                schema: "gateway",
                columns: table => new
                {
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    body = table.Column<string>(type: "jsonb", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dependencies = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_snapshot_resources", x => new { x.snapshot_id, x.kind, x.resource_id });
                    table.ForeignKey(
                        name: "fk_snapshot_resources_config_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalSchema: "gateway",
                        principalTable: "config_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "release_steps",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    phase = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    resource_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    before = table.Column<string>(type: "jsonb", nullable: true),
                    after = table.Column<string>(type: "jsonb", nullable: true),
                    before_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    after_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    http_status = table.Column<int>(type: "integer", nullable: true),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    compensation_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_release_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_release_steps_gateway_releases_release_id",
                        column: x => x.release_id,
                        principalSchema: "gateway",
                        principalTable: "releases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_config_snapshots_deployment_id",
                schema: "gateway",
                table: "config_snapshots",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_config_snapshots_deployment_id_version",
                schema: "gateway",
                table: "config_snapshots",
                columns: new[] { "deployment_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_drift_reports_deployment_id",
                schema: "gateway",
                table: "drift_reports",
                column: "deployment_id",
                unique: true,
                filter: "status = 'open'");

            migrationBuilder.CreateIndex(
                name: "ix_drift_reports_deployment_id_status",
                schema: "gateway",
                table: "drift_reports",
                columns: new[] { "deployment_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_reconcile_runs_deployment_id_started_at",
                schema: "gateway",
                table: "reconcile_runs",
                columns: new[] { "deployment_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_release_steps_release_id_sequence",
                schema: "gateway",
                table: "release_steps",
                columns: new[] { "release_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_releases_deployment_id",
                schema: "gateway",
                table: "releases",
                column: "deployment_id",
                unique: true,
                filter: "status IN ('queued', 'applying')");

            migrationBuilder.CreateIndex(
                name: "ix_releases_deployment_id_created_at",
                schema: "gateway",
                table: "releases",
                columns: new[] { "deployment_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_releases_snapshot_id",
                schema: "gateway",
                table: "releases",
                column: "snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_releases_status_created_at",
                schema: "gateway",
                table: "releases",
                columns: new[] { "status", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "drift_reports",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "observed_resources",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "reconcile_runs",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "release_steps",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "snapshot_resources",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "releases",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "config_snapshots",
                schema: "gateway");
        }
    }
}
