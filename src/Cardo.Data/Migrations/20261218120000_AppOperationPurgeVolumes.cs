using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>持久化应用卸载清理选项，并固定部署运行时资源短标识。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261218120000_AppOperationPurgeVolumes")]
    public partial class AppOperationPurgeVolumes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE app.deployment_operations
                    ADD COLUMN IF NOT EXISTS purge_volumes boolean NOT NULL DEFAULT false;

                ALTER TABLE app.deployments
                    ADD COLUMN IF NOT EXISTS runtime_key character varying(12);

                UPDATE app.deployments
                SET runtime_key = left(replace(id::text, '-', ''), 12)
                WHERE runtime_key IS NULL OR runtime_key = '';

                ALTER TABLE app.deployments
                    ALTER COLUMN runtime_key SET NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE app.deployments
                    DROP COLUMN IF EXISTS runtime_key;

                ALTER TABLE app.deployment_operations
                    DROP COLUMN IF EXISTS purge_volumes;
                """);
        }
    }
}
