using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3AuditRemediationGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_server_file_transfers_status",
                schema: "server",
                table: "file_transfers",
                sql: "status IN ('pending', 'succeeded', 'failed')");

            migrationBuilder.CreateIndex(
                name: "ix_server_agent_certificates_previous_serial",
                schema: "server",
                table: "agent_certificates",
                column: "previous_serial",
                filter: "previous_serial IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_server_file_transfers_status",
                schema: "server",
                table: "file_transfers");

            migrationBuilder.DropIndex(
                name: "ix_server_agent_certificates_previous_serial",
                schema: "server",
                table: "agent_certificates");
        }
    }
}
