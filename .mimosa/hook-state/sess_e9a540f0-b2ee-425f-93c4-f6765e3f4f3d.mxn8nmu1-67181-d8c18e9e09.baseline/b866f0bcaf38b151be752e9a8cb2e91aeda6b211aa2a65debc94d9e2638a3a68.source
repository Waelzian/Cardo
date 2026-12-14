using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase3NodeNetworksAndGatewayHostNode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "private_ip",
                schema: "server",
                table: "servers",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "public_ip",
                schema: "server",
                table: "servers",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tunnel_ip",
                schema: "server",
                table: "servers",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "host_node_id",
                schema: "control",
                table: "gateway_deployments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_host_node_id",
                schema: "control",
                table: "gateway_deployments",
                column: "host_node_id");

            migrationBuilder.AddForeignKey(
                name: "fk_gateway_deployments_servers_host_node_id",
                schema: "control",
                table: "gateway_deployments",
                column: "host_node_id",
                principalSchema: "server",
                principalTable: "servers",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_gateway_deployments_servers_host_node_id",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_host_node_id",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "private_ip",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "public_ip",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "tunnel_ip",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "host_node_id",
                schema: "control",
                table: "gateway_deployments");
        }
    }
}
