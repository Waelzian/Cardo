using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>允许已吊销代理名称复用，并清理已软删除部署遗留的证书绑定。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261218090000_GatewayAgentRevokedNameReuseAndOrphanCertificateBindings")]
    public partial class GatewayAgentRevokedNameReuseAndOrphanCertificateBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM gateway.certificate_bindings AS b
                USING control.gateway_deployments AS d
                WHERE b.deployment_id = d.id
                  AND d.deleted_at IS NOT NULL;
                """);

            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS gateway.ix_gateway_agents_deployment_id_name;
                CREATE UNIQUE INDEX IF NOT EXISTS ix_gateway_agents_deployment_id_name
                    ON gateway.gateway_agents (deployment_id, name)
                    WHERE status <> 'revoked';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS gateway.ix_gateway_agents_deployment_id_name;
                CREATE UNIQUE INDEX IF NOT EXISTS ix_gateway_agents_deployment_id_name
                    ON gateway.gateway_agents (deployment_id, name);
                """);
        }
    }
}
