using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>记录网关部署健康状态开始变化的时间，支撑持续不健康告警。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261217120000_GatewayHealthChangedAt")]
    public partial class GatewayHealthChangedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE control.gateway_deployments
                    ADD COLUMN IF NOT EXISTS last_health_changed_at timestamptz;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE control.gateway_deployments
                    DROP COLUMN IF EXISTS last_health_changed_at;
                """);
        }
    }
}
