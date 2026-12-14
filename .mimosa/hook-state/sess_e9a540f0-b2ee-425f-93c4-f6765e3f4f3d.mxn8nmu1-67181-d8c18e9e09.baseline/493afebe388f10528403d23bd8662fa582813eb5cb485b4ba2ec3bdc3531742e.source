using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveControlEnvironment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_gateway_deployments_control_environments_environment_id",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropForeignKey(
                name: "fk_servers_control_environments_environment_id",
                schema: "server",
                table: "servers");

            migrationBuilder.DropTable(
                name: "environments",
                schema: "control");

            migrationBuilder.DropIndex(
                name: "ix_servers_environment_id",
                schema: "server",
                table: "servers");

            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_environment_id_name",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_environment_id_sort_order",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "server",
                table: "servers");

            migrationBuilder.DropColumn(
                name: "environment_id",
                schema: "control",
                table: "gateway_deployments");

            // 旧模型下同名网关可以分属不同环境；去掉 environment_id 后 name 变为全局唯一。
            // 建唯一索引前先消歧：按创建时间保留最早的名称，其余追加 id 前 8 位，
            // 避免历史数据直接炸掉建索引步骤（只做一次，Down 不还原）。
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT id,
                           ROW_NUMBER() OVER (PARTITION BY name ORDER BY created_at, id) AS rn
                    FROM control.gateway_deployments
                    WHERE deleted_at IS NULL
                )
                UPDATE control.gateway_deployments AS d
                SET name = d.name || '-' || left(d.id::text, 8),
                    updated_at = now()
                FROM ranked AS r
                WHERE d.id = r.id AND r.rn > 1;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_name",
                schema: "control",
                table: "gateway_deployments",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_sort_order",
                schema: "control",
                table: "gateway_deployments",
                column: "sort_order");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_name",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropIndex(
                name: "ix_gateway_deployments_sort_order",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "server",
                table: "servers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: "control",
                table: "gateway_deployments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "environments",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_environments", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_servers_environment_id",
                schema: "server",
                table: "servers",
                column: "environment_id");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_environment_id_name",
                schema: "control",
                table: "gateway_deployments",
                columns: new[] { "environment_id", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_deployments_environment_id_sort_order",
                schema: "control",
                table: "gateway_deployments",
                columns: new[] { "environment_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ix_environments_name",
                schema: "control",
                table: "environments",
                column: "name",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_environments_sort_order",
                schema: "control",
                table: "environments",
                column: "sort_order");

            migrationBuilder.AddForeignKey(
                name: "fk_gateway_deployments_control_environments_environment_id",
                schema: "control",
                table: "gateway_deployments",
                column: "environment_id",
                principalSchema: "control",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_servers_control_environments_environment_id",
                schema: "server",
                table: "servers",
                column: "environment_id",
                principalSchema: "control",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
