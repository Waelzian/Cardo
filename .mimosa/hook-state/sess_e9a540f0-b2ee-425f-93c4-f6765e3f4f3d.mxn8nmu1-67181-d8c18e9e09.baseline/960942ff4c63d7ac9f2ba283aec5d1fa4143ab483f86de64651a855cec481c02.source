using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class M3AgentUpdates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_releases",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    arch = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    signature = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_releases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "agent_update_jobs",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    scope_value = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stage = table.Column<int>(type: "integer", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_update_jobs", x => x.id);
                    table.CheckConstraint("ck_agent_update_jobs_status", "status IN ('running', 'paused', 'completed', 'failed')");
                    table.ForeignKey(
                        name: "fk_agent_update_jobs_agent_releases_release_id",
                        column: x => x.release_id,
                        principalSchema: "server",
                        principalTable: "agent_releases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "agent_update_targets",
                schema: "server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stage = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_agent_update_targets", x => x.id);
                    table.CheckConstraint("ck_agent_update_targets_status", "status IN ('pending', 'running', 'succeeded', 'failed')");
                    table.ForeignKey(
                        name: "fk_agent_update_targets_agent_update_jobs_job_id",
                        column: x => x.job_id,
                        principalSchema: "server",
                        principalTable: "agent_update_jobs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_agent_update_targets_servers_server_id",
                        column: x => x.server_id,
                        principalSchema: "server",
                        principalTable: "servers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agent_releases_created_at",
                schema: "server",
                table: "agent_releases",
                column: "created_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_agent_releases_platform_arch_version",
                schema: "server",
                table: "agent_releases",
                columns: new[] { "platform", "arch", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_update_jobs_created_at_id",
                schema: "server",
                table: "agent_update_jobs",
                columns: new[] { "created_at", "id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_agent_update_jobs_release_id",
                schema: "server",
                table: "agent_update_jobs",
                column: "release_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_update_targets_job_id_server_id",
                schema: "server",
                table: "agent_update_targets",
                columns: new[] { "job_id", "server_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_agent_update_targets_server_id",
                schema: "server",
                table: "agent_update_targets",
                column: "server_id");

            migrationBuilder.CreateIndex(
                name: "ix_agent_update_targets_status_stage",
                schema: "server",
                table: "agent_update_targets",
                columns: new[] { "status", "stage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_update_targets",
                schema: "server");

            migrationBuilder.DropTable(
                name: "agent_update_jobs",
                schema: "server");

            migrationBuilder.DropTable(
                name: "agent_releases",
                schema: "server");
        }
    }
}
