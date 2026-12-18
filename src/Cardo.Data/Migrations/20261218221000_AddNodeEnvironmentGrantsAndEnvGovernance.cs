using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations;

/// <summary>新增节点环境授权/配额表，并为环境空间增加审批与 MFA 治理开关。</summary>
[DbContext(typeof(CardoDbContext))]
[Migration("20261218221000_AddNodeEnvironmentGrantsAndEnvGovernance")]
public partial class AddNodeEnvironmentGrantsAndEnvGovernance : Migration
{
    private const string DefaultEnvId = "00000000-0000-0000-0000-000000000001";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "require_approval_for_deploy",
            schema: "platform",
            table: "environments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "require_mfa_for_release",
            schema: "platform",
            table: "environments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "environment_grants",
            schema: "server",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                node_id = table.Column<Guid>(type: "uuid", nullable: false),
                environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                allow_host_network = table.Column<bool>(type: "boolean", nullable: false),
                allow_process_apps = table.Column<bool>(type: "boolean", nullable: false),
                allowed_bind_paths = table.Column<List<string>>(type: "text[]", nullable: false),
                max_deployments = table.Column<int>(type: "integer", nullable: true),
                max_cpu_cores = table.Column<double>(type: "double precision", nullable: true),
                max_memory_bytes = table.Column<long>(type: "bigint", nullable: true),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_server_environment_grants", x => x.id);
                table.ForeignKey(
                    name: "fk_server_environment_grants_environments_environment_id",
                    column: x => x.environment_id,
                    principalSchema: "platform",
                    principalTable: "environments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_server_environment_grants_servers_node_id",
                    column: x => x.node_id,
                    principalSchema: "server",
                    principalTable: "servers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_server_environment_grants_node_id_environment_id",
            schema: "server",
            table: "environment_grants",
            columns: ["node_id", "environment_id"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_server_environment_grants_environment_id",
            schema: "server",
            table: "environment_grants",
            column: "environment_id");

        migrationBuilder.Sql($$"""
            UPDATE platform.environments
            SET require_approval_for_deploy = TRUE,
                require_mfa_for_release = TRUE
            WHERE tier = 'production'
              AND id <> '{{DefaultEnvId}}'::uuid;

            INSERT INTO server.environment_grants (
                id, node_id, environment_id,
                allow_host_network, allow_process_apps, allowed_bind_paths,
                max_deployments, max_cpu_cores, max_memory_bytes,
                created_at_utc, updated_at_utc, created_by_user_id
            )
            SELECT
                id, id, '{{DefaultEnvId}}'::uuid,
                TRUE, TRUE, ARRAY['*']::text[],
                NULL, NULL, NULL,
                NOW(), NOW(), NULL
            FROM server.servers
            ON CONFLICT (node_id, environment_id) DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "environment_grants",
            schema: "server");

        migrationBuilder.DropColumn(
            name: "require_approval_for_deploy",
            schema: "platform",
            table: "environments");

        migrationBuilder.DropColumn(
            name: "require_mfa_for_release",
            schema: "platform",
            table: "environments");
    }
}
