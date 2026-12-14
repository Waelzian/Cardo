using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>灰度目标支持 skipped 状态；批次等待超时改用批次开始时间。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261203120000_M3AgentUpdateSkips")]
    public partial class M3AgentUpdateSkips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "stage_started_at",
                schema: "server",
                table: "agent_update_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE server.agent_update_jobs SET stage_started_at = created_at WHERE stage_started_at IS NULL;");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "stage_started_at",
                schema: "server",
                table: "agent_update_jobs",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.DropCheckConstraint(
                name: "ck_agent_update_targets_status",
                schema: "server",
                table: "agent_update_targets");

            migrationBuilder.AddCheckConstraint(
                name: "ck_agent_update_targets_status",
                schema: "server",
                table: "agent_update_targets",
                sql: "status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_agent_update_targets_status",
                schema: "server",
                table: "agent_update_targets");

            migrationBuilder.AddCheckConstraint(
                name: "ck_agent_update_targets_status",
                schema: "server",
                table: "agent_update_targets",
                sql: "status IN ('pending', 'running', 'succeeded', 'failed')");

            migrationBuilder.DropColumn(
                name: "stage_started_at",
                schema: "server",
                table: "agent_update_jobs");
        }
    }
}
