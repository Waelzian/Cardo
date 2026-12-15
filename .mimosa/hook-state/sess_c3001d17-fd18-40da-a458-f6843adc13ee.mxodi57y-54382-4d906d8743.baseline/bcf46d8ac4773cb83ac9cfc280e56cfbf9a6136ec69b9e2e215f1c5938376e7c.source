using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayRuntimeManifestAndInstanceOps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "skipped_targets",
                schema: "gateway",
                table: "plugin_installations",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "target_instance_ids",
                schema: "gateway",
                table: "plugin_installations",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<Guid>(
                name: "instance_id",
                schema: "gateway",
                table: "plugin_installation_steps",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "runtime_validation_error",
                schema: "gateway",
                table: "gateway_instances",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "instance_id",
                schema: "gateway",
                table: "agent_commands",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_plugin_installation_steps_instance_id",
                schema: "gateway",
                table: "plugin_installation_steps",
                column: "instance_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_enrollment_tokens_instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                column: "instance_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_commands_instance_id",
                schema: "gateway",
                table: "agent_commands",
                column: "instance_id");

            migrationBuilder.AddForeignKey(
                name: "fk_agent_commands_gateway_instances_instance_id",
                schema: "gateway",
                table: "agent_commands",
                column: "instance_id",
                principalSchema: "gateway",
                principalTable: "gateway_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_agent_enrollment_tokens_gateway_instances_instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens",
                column: "instance_id",
                principalSchema: "gateway",
                principalTable: "gateway_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_plugin_installation_steps_gateway_instances_instance_id",
                schema: "gateway",
                table: "plugin_installation_steps",
                column: "instance_id",
                principalSchema: "gateway",
                principalTable: "gateway_instances",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // 旧命令按代理 1:1 绑定关系回填实例；步骤与父操作同步带过。
            migrationBuilder.Sql("""
                UPDATE gateway.agent_commands c
                SET instance_id = a.instance_id
                FROM gateway.gateway_agents a
                WHERE c.agent_id = a.id
                  AND c.instance_id IS NULL
                  AND a.instance_id IS NOT NULL;

                UPDATE gateway.plugin_installation_steps s
                SET instance_id = c.instance_id
                FROM gateway.agent_commands c
                WHERE s.command_id = c.id
                  AND s.instance_id IS NULL
                  AND c.instance_id IS NOT NULL;

                UPDATE gateway.plugin_installations i
                SET target_instance_ids = COALESCE(
                    (
                        SELECT jsonb_agg(DISTINCT c.instance_id)
                        FROM gateway.agent_commands c
                        WHERE c.installation_id = i.id
                          AND c.instance_id IS NOT NULL
                    ),
                    '[]'::jsonb);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_agent_commands_gateway_instances_instance_id",
                schema: "gateway",
                table: "agent_commands");

            migrationBuilder.DropForeignKey(
                name: "fk_agent_enrollment_tokens_gateway_instances_instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens");

            migrationBuilder.DropForeignKey(
                name: "fk_plugin_installation_steps_gateway_instances_instance_id",
                schema: "gateway",
                table: "plugin_installation_steps");

            migrationBuilder.DropIndex(
                name: "ix_plugin_installation_steps_instance_id",
                schema: "gateway",
                table: "plugin_installation_steps");

            migrationBuilder.DropIndex(
                name: "ix_agent_enrollment_tokens_instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens");

            migrationBuilder.DropIndex(
                name: "ix_agent_commands_instance_id",
                schema: "gateway",
                table: "agent_commands");

            migrationBuilder.DropColumn(
                name: "skipped_targets",
                schema: "gateway",
                table: "plugin_installations");

            migrationBuilder.DropColumn(
                name: "target_instance_ids",
                schema: "gateway",
                table: "plugin_installations");

            migrationBuilder.DropColumn(
                name: "instance_id",
                schema: "gateway",
                table: "plugin_installation_steps");

            migrationBuilder.DropColumn(
                name: "runtime_validation_error",
                schema: "gateway",
                table: "gateway_instances");

            migrationBuilder.DropColumn(
                name: "instance_id",
                schema: "gateway",
                table: "agent_enrollment_tokens");

            migrationBuilder.DropColumn(
                name: "instance_id",
                schema: "gateway",
                table: "agent_commands");
        }
    }
}
