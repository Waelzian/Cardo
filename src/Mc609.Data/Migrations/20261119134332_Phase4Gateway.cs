using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4Gateway : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gateway");

            migrationBuilder.CreateTable(
                name: "applications",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_applications", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "clusters",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    yarp = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clusters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "config_snapshots",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    yarp_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_config_snapshots", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "destinations",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cluster_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    address = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    host = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: true),
                    metadata = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_destinations", x => x.id);
                    table.ForeignKey(
                        name: "fk_destinations_clusters_cluster_id",
                        column: x => x.cluster_id,
                        principalSchema: "gateway",
                        principalTable: "clusters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "routes",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    cluster_id = table.Column<Guid>(type: "uuid", nullable: false),
                    protection = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resource_identifier = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    required_scopes = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    strip_authorization = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    hosts = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    path_prefix = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    path_pattern = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    strip_prefix = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    methods = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    yarp = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_routes", x => x.id);
                    table.CheckConstraint("ck_gateway_routes_match", "cardinality(hosts) > 0 or path_prefix is not null or path_pattern is not null");
                    table.CheckConstraint("ck_gateway_routes_protection", "protection in ('bearer','session','public')");
                    table.CheckConstraint("ck_gateway_routes_resource", "(protection = 'bearer') = (resource_identifier is not null)");
                    table.CheckConstraint("ck_gateway_routes_scopes", "protection = 'bearer' or cardinality(required_scopes) = 0");
                    table.CheckConstraint("ck_gateway_routes_strip_prefix", "strip_prefix = false or path_prefix is not null");
                    table.ForeignKey(
                        name: "fk_routes_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "gateway",
                        principalTable: "applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_routes_clusters_cluster_id",
                        column: x => x.cluster_id,
                        principalSchema: "gateway",
                        principalTable: "clusters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "published_pointer",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_published_pointer", x => x.id);
                    table.CheckConstraint("ck_gateway_pointer_single_row", "id = 1");
                    table.ForeignKey(
                        name: "fk_published_pointer_config_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalSchema: "gateway",
                        principalTable: "config_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_applications_name",
                schema: "gateway",
                table: "applications",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clusters_name",
                schema: "gateway",
                table: "clusters",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_config_snapshots_created_at",
                schema: "gateway",
                table: "config_snapshots",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_config_snapshots_version",
                schema: "gateway",
                table: "config_snapshots",
                column: "version",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_destinations_cluster_id_name",
                schema: "gateway",
                table: "destinations",
                columns: new[] { "cluster_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_published_pointer_snapshot_id",
                schema: "gateway",
                table: "published_pointer",
                column: "snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_routes_application_id",
                schema: "gateway",
                table: "routes",
                column: "application_id");

            migrationBuilder.CreateIndex(
                name: "ix_routes_cluster_id",
                schema: "gateway",
                table: "routes",
                column: "cluster_id");

            migrationBuilder.CreateIndex(
                name: "ix_routes_name",
                schema: "gateway",
                table: "routes",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_routes_resource_identifier",
                schema: "gateway",
                table: "routes",
                column: "resource_identifier");

            // 内置 viewer 角色获得网关只读；platform-admin 依赖通配权限，不需要逐项插入。
            migrationBuilder.Sql("""
                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT '22222222-2222-4222-8222-222222222222'::uuid, 'gateway.read'
                WHERE EXISTS (
                    SELECT 1 FROM identity.roles
                    WHERE id = '22222222-2222-4222-8222-222222222222'::uuid
                )
                ON CONFLICT (role_id, permission) DO NOTHING;
                """);

            // 资源级离线同意上线：历史空资源的离线同意行置为撤销，并撤销对应刷新令牌。
            // 项目未交付，不做数据回填；平台级离线同意仍可按新规则重新创建。
            migrationBuilder.Sql("""
                UPDATE oidc.consents
                SET revoked_at = now()
                WHERE scope_name = 'offline_access'
                  AND resource_id IS NULL
                  AND revoked_at IS NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE identity.refresh_tokens
                SET revoked_at = now()
                WHERE revoked_at IS NULL
                  AND resource_identifier IS NULL
                  AND 'offline_access' = ANY(string_to_array(scope, ' '));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM identity.role_permissions
                WHERE role_id = '22222222-2222-4222-8222-222222222222'::uuid
                  AND permission = 'gateway.read';
                """);

            migrationBuilder.DropTable(
                name: "destinations",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "published_pointer",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "routes",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "config_snapshots",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "applications",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "clusters",
                schema: "gateway");
        }
    }
}
