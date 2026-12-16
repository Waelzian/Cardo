using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>协议 v4 能力清单快照与审计查询常用过滤列索引。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261216090000_AgentProtocolV4AndObservabilityIndexes")]
    public partial class AgentProtocolV4AndObservabilityIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE server.server_agents
                    ADD COLUMN IF NOT EXISTS capability_manifest jsonb,
                    ADD COLUMN IF NOT EXISTS capability_observed_at timestamptz;
                """);

            migrationBuilder.Sql(
                """
                CREATE INDEX IF NOT EXISTS ix_platform_audit_events_actor_id_occurred_at
                    ON platform.audit_events (actor_id, occurred_at DESC);
                CREATE INDEX IF NOT EXISTS ix_platform_audit_events_result_occurred_at
                    ON platform.audit_events (result, occurred_at DESC);
                CREATE INDEX IF NOT EXISTS ix_platform_audit_events_request_id
                    ON platform.audit_events (request_id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS platform.ix_platform_audit_events_actor_id_occurred_at;
                DROP INDEX IF EXISTS platform.ix_platform_audit_events_result_occurred_at;
                DROP INDEX IF EXISTS platform.ix_platform_audit_events_request_id;
                ALTER TABLE server.server_agents
                    DROP COLUMN IF EXISTS capability_manifest,
                    DROP COLUMN IF EXISTS capability_observed_at;
                """);
        }
    }
}
