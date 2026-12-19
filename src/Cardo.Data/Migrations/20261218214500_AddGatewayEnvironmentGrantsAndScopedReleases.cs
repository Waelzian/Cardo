using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations;

/// <summary>新增网关环境授权表，并为网关发布增加环境作用域字段。</summary>
[DbContext(typeof(CardoDbContext))]
[Migration("20261218214500_AddGatewayEnvironmentGrantsAndScopedReleases")]
public partial class AddGatewayEnvironmentGrantsAndScopedReleases : Migration
{
    private const string DefaultEnvId = "00000000-0000-0000-0000-000000000001";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "environment_grants",
            schema: "gateway",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                allowed_hostnames = table.Column<List<string>>(type: "text[]", nullable: false),
                allowed_path_prefixes = table.Column<List<string>>(type: "text[]", nullable: false),
                allow_stream_routes = table.Column<bool>(type: "boolean", nullable: false),
                allow_native_resources = table.Column<bool>(type: "boolean", nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_environment_grants", x => x.id);
                table.ForeignKey(
                    name: "fk_environment_grants_environments_environment_id",
                    column: x => x.environment_id,
                    principalSchema: "platform",
                    principalTable: "environments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_environment_grants_gateway_deployments_deployment_id",
                    column: x => x.deployment_id,
                    principalSchema: "control",
                    principalTable: "gateway_deployments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_environment_grants_deployment_id_environment_id",
            schema: "gateway",
            table: "environment_grants",
            columns: ["deployment_id", "environment_id"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_environment_grants_environment_id",
            schema: "gateway",
            table: "environment_grants",
            column: "environment_id");

        migrationBuilder.AddColumn<Guid>(
            name: "scope_environment_id",
            schema: "gateway",
            table: "releases",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_releases_scope_environment_id",
            schema: "gateway",
            table: "releases",
            column: "scope_environment_id");

        migrationBuilder.AddForeignKey(
            name: "fk_releases_environments_scope_environment_id",
            schema: "gateway",
            table: "releases",
            column: "scope_environment_id",
            principalSchema: "platform",
            principalTable: "environments",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.Sql($$"""
            INSERT INTO gateway.environment_grants (
                id, deployment_id, environment_id,
                allowed_hostnames, allowed_path_prefixes,
                allow_stream_routes, allow_native_resources,
                created_at_utc, updated_at_utc, created_by_user_id
            )
            SELECT
                id, id, '{{DefaultEnvId}}'::uuid,
                ARRAY['*']::text[], ARRAY[]::text[],
                TRUE, TRUE,
                NOW(), NOW(), NULL
            FROM control.gateway_deployments
            WHERE deleted_at IS NULL
            ON CONFLICT (deployment_id, environment_id) DO NOTHING;

            UPDATE gateway.releases
            SET scope_environment_id = '{{DefaultEnvId}}'::uuid
            WHERE scope_environment_id IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_releases_environments_scope_environment_id",
            schema: "gateway",
            table: "releases");

        migrationBuilder.DropIndex(
            name: "ix_releases_scope_environment_id",
            schema: "gateway",
            table: "releases");

        migrationBuilder.DropColumn(
            name: "scope_environment_id",
            schema: "gateway",
            table: "releases");

        migrationBuilder.DropTable(
            name: "environment_grants",
            schema: "gateway");
    }
}
