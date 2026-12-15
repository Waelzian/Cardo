using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>
    /// 遥测样点按 (server_id, sampled_at) 唯一：代理在“服务端已提交但响应丢失”时会重发，
    /// 幂等插入避免同一样点重复进入 rollup。
    /// </summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261207120000_ServerMetricSampleDedupe")]
    public partial class ServerMetricSampleDedupe : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 先清理历史重复行，保留 id 最小的一条，否则唯一索引无法建立。
            migrationBuilder.Sql(
                """
                DELETE FROM server.server_metric_samples AS duplicate
                USING (
                    SELECT id,
                           sampled_at,
                           ROW_NUMBER() OVER (
                               PARTITION BY server_id, sampled_at
                               ORDER BY id) AS rn
                    FROM server.server_metric_samples
                ) AS ranked
                WHERE duplicate.id = ranked.id
                  AND duplicate.sampled_at = ranked.sampled_at
                  AND ranked.rn > 1;
                """);

            migrationBuilder.CreateIndex(
                name: "ux_server_metric_samples_server_id_sampled_at",
                schema: "server",
                table: "server_metric_samples",
                columns: ["server_id", "sampled_at"],
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_server_metric_samples_server_id_sampled_at",
                schema: "server",
                table: "server_metric_samples");
        }
    }
}
