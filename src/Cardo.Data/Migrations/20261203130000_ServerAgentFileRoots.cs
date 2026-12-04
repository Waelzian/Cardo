using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>代理上报的文件根目录白名单；面板用它作为文件页签默认路径。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261203130000_ServerAgentFileRoots")]
    public partial class ServerAgentFileRoots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE server.server_agents ADD COLUMN IF NOT EXISTS files_roots jsonb NOT NULL DEFAULT '[]'::jsonb;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE server.server_agents DROP COLUMN IF EXISTS files_roots;");
        }
    }
}
