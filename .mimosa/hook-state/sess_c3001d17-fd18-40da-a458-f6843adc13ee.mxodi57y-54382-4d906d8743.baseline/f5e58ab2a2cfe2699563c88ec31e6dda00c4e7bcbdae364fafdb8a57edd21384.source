using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayMetricInstanceRollup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_metric_rollups",
                schema: "gateway",
                table: "metric_rollups");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_deployments_health",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.AddColumn<Guid>(
                name: "instance_id",
                schema: "gateway",
                table: "metric_rollups",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddPrimaryKey(
                name: "pk_metric_rollups",
                schema: "gateway",
                table: "metric_rollups",
                columns: new[] { "deployment_id", "instance_id", "bucket_at" });

            migrationBuilder.CreateIndex(
                name: "ix_metric_rollups_instance_id_bucket_at",
                schema: "gateway",
                table: "metric_rollups",
                columns: new[] { "instance_id", "bucket_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_deployments_health",
                schema: "control",
                table: "gateway_deployments",
                sql: "last_health_status IN ('unknown', 'healthy', 'degraded', 'unreachable', 'unauthorized')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_metric_rollups",
                schema: "gateway",
                table: "metric_rollups");

            migrationBuilder.DropIndex(
                name: "ix_metric_rollups_instance_id_bucket_at",
                schema: "gateway",
                table: "metric_rollups");

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_deployments_health",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "instance_id",
                schema: "gateway",
                table: "metric_rollups");

            migrationBuilder.AddPrimaryKey(
                name: "pk_metric_rollups",
                schema: "gateway",
                table: "metric_rollups",
                columns: new[] { "deployment_id", "bucket_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_deployments_health",
                schema: "control",
                table: "gateway_deployments",
                sql: "last_health_status IN ('unknown', 'healthy', 'unreachable', 'unauthorized')");
        }
    }
}
