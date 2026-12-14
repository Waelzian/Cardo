using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayClusterLeases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // gateway.cluster_leases 由 Dapper 独占读写，EF 不映射实体；schema 仍由迁移创建。
            migrationBuilder.Sql(
                """
                CREATE TABLE gateway.cluster_leases (
                    deployment_id uuid NOT NULL,
                    owner character varying(100) NOT NULL,
                    expires_at timestamp with time zone NOT NULL,
                    acquired_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_cluster_leases PRIMARY KEY (deployment_id)
                );

                CREATE INDEX ix_cluster_leases_expires_at
                    ON gateway.cluster_leases (expires_at);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS gateway.cluster_leases;");
        }
    }
}
