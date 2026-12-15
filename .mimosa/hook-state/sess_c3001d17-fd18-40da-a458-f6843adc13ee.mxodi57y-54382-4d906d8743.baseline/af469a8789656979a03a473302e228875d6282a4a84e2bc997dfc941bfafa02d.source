using System;
using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261215090000_AddGatewayAgentProtocolLifecycle")]
    public partial class AddGatewayAgentProtocolLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_error_at",
                schema: "gateway",
                table: "gateway_agents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_error_code",
                schema: "gateway",
                table: "gateway_agents",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reenroll_required_at",
                schema: "gateway",
                table: "gateway_agents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_agents_status",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_agents_status",
                schema: "gateway",
                table: "gateway_agents",
                sql: "status IN ('pending', 'active', 'draining', 'revoked')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE gateway.gateway_agents
                SET status = 'active'
                WHERE status IN ('pending', 'draining');
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_gateway_agents_status",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.AddCheckConstraint(
                name: "ck_gateway_agents_status",
                schema: "gateway",
                table: "gateway_agents",
                sql: "status IN ('active', 'revoked')");

            migrationBuilder.DropColumn(
                name: "last_error_at",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.DropColumn(
                name: "last_error_code",
                schema: "gateway",
                table: "gateway_agents");

            migrationBuilder.DropColumn(
                name: "reenroll_required_at",
                schema: "gateway",
                table: "gateway_agents");
        }
    }
}
