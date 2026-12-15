using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewaySourceAppDeployment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments",
                column: "source_app_deployment_id");

            migrationBuilder.CreateIndex(
                name: "ux_gateway_deployments_source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments",
                column: "source_app_deployment_id",
                unique: true,
                filter: "deleted_at IS NULL AND source_app_deployment_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropIndex(
                name: "ux_gateway_deployments_source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "source_app_deployment_id",
                schema: "control",
                table: "gateway_deployments");
        }
    }
}
