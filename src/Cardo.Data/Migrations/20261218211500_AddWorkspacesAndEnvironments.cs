using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations;

/// <summary>新增项目、环境与成员授权表，并为业务实体补充默认环境归属。</summary>
[DbContext(typeof(CardoDbContext))]
[Migration("20261218211500_AddWorkspacesAndEnvironments")]
public partial class AddWorkspacesAndEnvironments : Migration
{
    private static readonly Guid DefaultWorkspaceId = new("00000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset SeedTimestamp = new(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);

    private static readonly (string Schema, string Table, string IndexName)[] ScopedTables =
    [
        ("app", "deployments", "ix_app_deployments_environment_id"),
        ("control", "certificates", "ix_certificates_environment_id"),
        ("control", "certificate_orders", "ix_certificate_orders_environment_id"),
        ("platform", "alert_rules", "ix_alert_rules_environment_id"),
        ("platform", "alert_events", "ix_alert_events_environment_id"),
        ("platform", "alert_notification_channels", "ix_alert_notification_channels_environment_id"),
        ("gateway", "applications", "ix_applications_environment_id"),
        ("gateway", "routes", "ix_routes_environment_id"),
        ("gateway", "upstream_clusters", "ix_upstream_clusters_environment_id"),
        ("gateway", "destinations", "ix_destinations_environment_id"),
        ("gateway", "consumers", "ix_consumers_environment_id"),
        ("gateway", "consumer_groups", "ix_consumer_groups_environment_id"),
        ("gateway", "route_policies", "ix_route_policies_environment_id"),
        ("gateway", "certificate_bindings", "ix_certificate_bindings_environment_id"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(name: "platform");

        migrationBuilder.CreateTable(
            name: "projects",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("pk_projects", x => x.id));

        migrationBuilder.CreateTable(
            name: "environments",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                tier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_environments", x => x.id);
                table.CheckConstraint("ck_environments_tier", "tier IN ('development', 'staging', 'production')");
                table.ForeignKey(
                    name: "fk_environments_projects_project_id",
                    column: x => x.project_id,
                    principalSchema: "platform",
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "environment_memberships",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                environment_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_environment_memberships", x => x.id);
                table.CheckConstraint("ck_environment_memberships_role", "role IN ('admin', 'operator', 'viewer')");
                table.ForeignKey(
                    name: "fk_environment_memberships_environments_environment_id",
                    column: x => x.environment_id,
                    principalSchema: "platform",
                    principalTable: "environments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_projects_slug",
            schema: "platform",
            table: "projects",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_environments_project_id_slug",
            schema: "platform",
            table: "environments",
            columns: ["project_id", "slug"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_environment_memberships_environment_id_user_id",
            schema: "platform",
            table: "environment_memberships",
            columns: ["environment_id", "user_id"],
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_environment_memberships_user_id",
            schema: "platform",
            table: "environment_memberships",
            column: "user_id");

        migrationBuilder.InsertData(
            schema: "platform",
            table: "projects",
            columns: ["id", "slug", "name", "description", "is_default", "created_at_utc", "updated_at_utc"],
            columnTypes: ["uuid", "character varying(64)", "character varying(100)", "character varying(500)", "boolean", "timestamp with time zone", "timestamp with time zone"],
            values: [DefaultWorkspaceId, "default", "Default", "默认项目空间，承接平台存量资源。", true, SeedTimestamp, SeedTimestamp]);

        migrationBuilder.InsertData(
            schema: "platform",
            table: "environments",
            columns: ["id", "project_id", "slug", "name", "tier", "description", "is_default", "created_at_utc", "updated_at_utc"],
            columnTypes: ["uuid", "uuid", "character varying(64)", "character varying(100)", "character varying(16)", "character varying(500)", "boolean", "timestamp with time zone", "timestamp with time zone"],
            values: [DefaultWorkspaceId, DefaultWorkspaceId, "default", "Default", "production", "默认运行环境。", true, SeedTimestamp, SeedTimestamp]);

        foreach (var (schema, table, indexName) in ScopedTables)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "environment_id",
                schema: schema,
                table: table,
                type: "uuid",
                nullable: false,
                defaultValue: DefaultWorkspaceId);

            migrationBuilder.CreateIndex(
                name: indexName,
                schema: schema,
                table: table,
                column: "environment_id");

            migrationBuilder.AddForeignKey(
                name: $"fk_{table}_environments_environment_id",
                schema: schema,
                table: table,
                column: "environment_id",
                principalSchema: "platform",
                principalTable: "environments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        UpdateUniqueIndexesUp(migrationBuilder);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        UpdateUniqueIndexesDown(migrationBuilder);

        foreach (var (schema, table, indexName) in ScopedTables)
        {
            migrationBuilder.DropForeignKey(
                name: $"fk_{table}_environments_environment_id",
                schema: schema,
                table: table);

            migrationBuilder.DropIndex(name: indexName, schema: schema, table: table);
            migrationBuilder.DropColumn(name: "environment_id", schema: schema, table: table);
        }

        migrationBuilder.DropTable(name: "environment_memberships", schema: "platform");
        migrationBuilder.DropTable(name: "environments", schema: "platform");
        migrationBuilder.DropTable(name: "projects", schema: "platform");
    }

    private static void UpdateUniqueIndexesUp(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("ix_app_deployments_name", "deployments", "app");
        migrationBuilder.CreateIndex(
            name: "ix_app_deployments_environment_name",
            schema: "app",
            table: "deployments",
            columns: ["environment_id", "name"],
            unique: true,
            filter: "deleted_at IS NULL");

        migrationBuilder.DropIndex("ix_certificates_name", "certificates", "control");
        migrationBuilder.CreateIndex("ix_certificates_environment_id_name", "certificates", ["environment_id", "name"], "control", unique: true);

        migrationBuilder.DropIndex("ix_alert_notification_channels_name", "alert_notification_channels", "platform");
        migrationBuilder.CreateIndex("ix_alert_notification_channels_environment_id_name", "alert_notification_channels", ["environment_id", "name"], "platform", unique: true);

        migrationBuilder.DropIndex("ix_applications_deployment_id_name", "applications", "gateway");
        migrationBuilder.CreateIndex("ix_applications_environment_id_deployment_id_name", "applications", ["environment_id", "deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_upstream_clusters_deployment_id_name", "upstream_clusters", "gateway");
        migrationBuilder.CreateIndex("ix_upstream_clusters_environment_id_deployment_id_name", "upstream_clusters", ["environment_id", "deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_consumers_deployment_id_username", "consumers", "gateway");
        migrationBuilder.CreateIndex("ix_consumers_environment_id_deployment_id_username", "consumers", ["environment_id", "deployment_id", "username"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_consumer_groups_deployment_id_name", "consumer_groups", "gateway");
        migrationBuilder.CreateIndex("ix_consumer_groups_environment_id_deployment_id_name", "consumer_groups", ["environment_id", "deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_certificate_bindings_deployment_id_name", "certificate_bindings", "gateway");
        migrationBuilder.CreateIndex("ix_certificate_bindings_environment_id_deployment_id_name", "certificate_bindings", ["environment_id", "deployment_id", "name"], "gateway", unique: true);
    }

    private static void UpdateUniqueIndexesDown(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("ix_certificate_bindings_environment_id_deployment_id_name", "certificate_bindings", "gateway");
        migrationBuilder.CreateIndex("ix_certificate_bindings_deployment_id_name", "certificate_bindings", ["deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_consumer_groups_environment_id_deployment_id_name", "consumer_groups", "gateway");
        migrationBuilder.CreateIndex("ix_consumer_groups_deployment_id_name", "consumer_groups", ["deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_consumers_environment_id_deployment_id_username", "consumers", "gateway");
        migrationBuilder.CreateIndex("ix_consumers_deployment_id_username", "consumers", ["deployment_id", "username"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_upstream_clusters_environment_id_deployment_id_name", "upstream_clusters", "gateway");
        migrationBuilder.CreateIndex("ix_upstream_clusters_deployment_id_name", "upstream_clusters", ["deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_applications_environment_id_deployment_id_name", "applications", "gateway");
        migrationBuilder.CreateIndex("ix_applications_deployment_id_name", "applications", ["deployment_id", "name"], "gateway", unique: true);

        migrationBuilder.DropIndex("ix_alert_notification_channels_environment_id_name", "alert_notification_channels", "platform");
        migrationBuilder.CreateIndex("ix_alert_notification_channels_name", "alert_notification_channels", "name", "platform", unique: true);

        migrationBuilder.DropIndex("ix_certificates_environment_id_name", "certificates", "control");
        migrationBuilder.CreateIndex("ix_certificates_name", "certificates", "name", "control", unique: true);

        migrationBuilder.DropIndex("ix_app_deployments_environment_name", "deployments", "app");
        migrationBuilder.CreateIndex(
            name: "ix_app_deployments_name",
            schema: "app",
            table: "deployments",
            column: "name",
            unique: true,
            filter: "deleted_at IS NULL");
    }
}
