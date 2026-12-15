using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayCapabilityModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_upstream_clusters_lb_type",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_path_type",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.AddColumn<string>(
                name: "hash_key",
                schema: "gateway",
                table: "upstream_clusters",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hash_on",
                schema: "gateway",
                table: "upstream_clusters",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "health_check_type",
                schema: "gateway",
                table: "upstream_clusters",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "http");

            migrationBuilder.AddColumn<decimal>(
                name: "keepalive_pool_idle_timeout",
                schema: "gateway",
                table: "upstream_clusters",
                type: "numeric(6,3)",
                precision: 6,
                scale: 3,
                nullable: false,
                defaultValue: 60m);

            migrationBuilder.AddColumn<int>(
                name: "keepalive_pool_requests",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 1000);

            migrationBuilder.AddColumn<int>(
                name: "keepalive_pool_size",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 320);

            migrationBuilder.AddColumn<bool>(
                name: "passive_health_check_enabled",
                schema: "gateway",
                table: "upstream_clusters",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<int>>(
                name: "passive_healthy_http_statuses",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{200,201,202,204,206,301,302,303,304,307,308}'::integer[]");

            migrationBuilder.AddColumn<int>(
                name: "passive_healthy_successes",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "passive_unhealthy_http_failures",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<List<int>>(
                name: "passive_unhealthy_http_statuses",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{429,500,503}'::integer[]");

            migrationBuilder.AddColumn<int>(
                name: "passive_unhealthy_tcp_failures",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<int>(
                name: "passive_unhealthy_timeouts",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<decimal>(
                name: "retry_timeout",
                schema: "gateway",
                table: "upstream_clusters",
                type: "numeric(6,3)",
                precision: 6,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tls_ca_certs",
                schema: "gateway",
                table: "upstream_clusters",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "tls_verify",
                schema: "gateway",
                table: "upstream_clusters",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "warm_up_enabled",
                schema: "gateway",
                table: "upstream_clusters",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "warm_up_min_weight_percent",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<int>(
                name: "warm_up_seconds",
                schema: "gateway",
                table: "upstream_clusters",
                type: "integer",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AlterColumn<Guid>(
                name: "upstream_cluster_id",
                schema: "gateway",
                table: "routes",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<bool>(
                name: "enable_websocket",
                schema: "gateway",
                table: "routes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "method_scopes",
                schema: "gateway",
                table: "routes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "paths",
                schema: "gateway",
                table: "routes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "remote_addr",
                schema: "gateway",
                table: "routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "remote_addrs",
                schema: "gateway",
                table: "routes",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<string>(
                name: "server_addr",
                schema: "gateway",
                table: "routes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "server_port",
                schema: "gateway",
                table: "routes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sni",
                schema: "gateway",
                table: "routes",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "tls_passthrough",
                schema: "gateway",
                table: "routes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "traffic_split",
                schema: "gateway",
                table: "routes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "vars",
                schema: "gateway",
                table: "routes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "method_scopes",
                schema: "gateway",
                table: "route_policies",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "scope",
                schema: "gateway",
                table: "releases",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "full");

            migrationBuilder.AddColumn<string>(
                name: "data_plane_url",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plugin_catalog_hash",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "plugin_catalog_updated_at",
                schema: "control",
                table: "gateway_deployments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stream_probe_error",
                schema: "control",
                table: "gateway_deployments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "stream_probed_at",
                schema: "control",
                table: "gateway_deployments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "stream_supported",
                schema: "control",
                table: "gateway_deployments",
                type: "boolean",
                nullable: true);

            // 路由结构迁移：旧 path/path_type 回填为 paths，required_scopes 回填为方法级映射，
            // 之后再删除旧列，避免脚手架生成的 rename 丢失数据。
            migrationBuilder.Sql("""
                ALTER TABLE gateway.routes
                    ADD COLUMN kind character varying(10) NOT NULL DEFAULT 'http';
                ALTER TABLE gateway.routes
                    ADD COLUMN snis text[] NOT NULL DEFAULT '{}'::text[];

                ALTER TABLE gateway.release_steps
                    ADD COLUMN before_secrets text,
                    ADD COLUMN after_secrets text;
                ALTER TABLE gateway.release_steps
                    ALTER COLUMN resource_id TYPE character varying(200);
                ALTER TABLE gateway.observed_resources
                    ALTER COLUMN resource_id TYPE character varying(200);
                ALTER TABLE gateway.snapshot_resources
                    ALTER COLUMN resource_id TYPE character varying(200);

                UPDATE gateway.routes
                SET paths = jsonb_build_array(jsonb_build_object('value', path, 'type', path_type)),
                    method_scopes = CASE
                        WHEN cardinality(required_scopes) = 0 THEN '{}'::jsonb
                        WHEN cardinality(methods) = 1
                            THEN jsonb_build_object(methods[1], to_jsonb(required_scopes))
                        ELSE '{}'::jsonb
                    END;

                UPDATE gateway.route_policies p
                SET method_scopes = COALESCE((
                    SELECT CASE
                        WHEN cardinality(r.required_scopes) = 0 THEN '{}'::jsonb
                        WHEN cardinality(r.methods) = 1
                            THEN jsonb_build_object(r.methods[1], to_jsonb(r.required_scopes))
                        ELSE '{}'::jsonb
                    END
                    FROM gateway.routes r
                    WHERE r.id::text = p.route_id), '{}'::jsonb)
                WHERE p.required_scopes <> '';

                ALTER TABLE gateway.routes
                    DROP COLUMN path,
                    DROP COLUMN path_type,
                    DROP COLUMN required_scopes;
                ALTER TABLE gateway.route_policies
                    DROP COLUMN required_scopes;

                UPDATE gateway.upstream_clusters
                SET health_check_type = 'http',
                    keepalive_pool_size = 320,
                    keepalive_pool_idle_timeout = 60,
                    keepalive_pool_requests = 1000,
                    passive_healthy_http_statuses =
                        '{200,201,202,204,206,301,302,303,304,307,308}'::integer[],
                    passive_unhealthy_http_statuses = '{429,500,503}'::integer[],
                    passive_healthy_successes = 5,
                    passive_unhealthy_http_failures = 5,
                    passive_unhealthy_tcp_failures = 2,
                    passive_unhealthy_timeouts = 3,
                    warm_up_seconds = 60,
                    warm_up_min_weight_percent = 10;
                """);

            migrationBuilder.CreateTable(
                name: "certificates",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    usage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    system_managed = table.Column<bool>(type: "boolean", nullable: false),
                    pairs = table.Column<string>(type: "jsonb", nullable: false),
                    snis = table.Column<List<string>>(type: "text[]", nullable: false),
                    ssl_protocols = table.Column<List<string>>(type: "text[]", nullable: false),
                    client_ca = table.Column<string>(type: "text", nullable: true),
                    client_depth = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    not_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    renewal_failures = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificates", x => x.id);
                    table.CheckConstraint("ck_certificates_server_sni", "source <> 'manual' OR usage <> 'server' OR cardinality(snis) > 0");
                    table.CheckConstraint("ck_certificates_source", "source IN ('manual', 'acme')");
                    table.CheckConstraint("ck_certificates_status", "status IN ('pending', 'issuing', 'issued', 'failed', 'expiring', 'expired', 'sync_failed')");
                    table.CheckConstraint("ck_certificates_usage", "usage IN ('server', 'client')");
                    table.ForeignKey(
                        name: "fk_certificates_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consumer_groups",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    plugins = table.Column<string>(type: "jsonb", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consumer_groups", x => x.id);
                    table.ForeignKey(
                        name: "fk_consumer_groups_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "global_plugins",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plugins = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_global_plugins", x => x.deployment_id);
                    table.ForeignKey(
                        name: "fk_global_plugins_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plugin_catalog",
                schema: "gateway",
                columns: table => new
                {
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    schema = table.Column<string>(type: "jsonb", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_catalog", x => new { x.deployment_id, x.name });
                });

            migrationBuilder.CreateTable(
                name: "plugin_secrets",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    owner_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    field_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ciphertext = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plugin_secrets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "snapshot_secrets",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    field_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ciphertext = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_snapshot_secrets", x => x.id);
                    table.ForeignKey(
                        name: "fk_snapshot_secrets_config_snapshots_snapshot_id",
                        column: x => x.snapshot_id,
                        principalSchema: "gateway",
                        principalTable: "config_snapshots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consumers",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    consumer_group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consumers", x => x.id);
                    table.ForeignKey(
                        name: "fk_consumers_gateway_consumer_groups_consumer_group_id",
                        column: x => x.consumer_group_id,
                        principalSchema: "gateway",
                        principalTable: "consumer_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_consumers_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "consumer_credentials",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    key_ciphertext = table.Column<string>(type: "text", nullable: false),
                    key_prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    key_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consumer_credentials", x => x.id);
                    table.ForeignKey(
                        name: "fk_consumer_credentials_consumers_consumer_id",
                        column: x => x.consumer_id,
                        principalSchema: "gateway",
                        principalTable: "consumers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "route_consumer_bindings",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    route_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    consumer_group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_consumer_bindings", x => x.id);
                    table.CheckConstraint("ck_route_consumer_bindings_target", "(consumer_id IS NOT NULL AND consumer_group_id IS NULL) OR (consumer_id IS NULL AND consumer_group_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_route_consumer_bindings_consumer_groups_consumer_group_id",
                        column: x => x.consumer_group_id,
                        principalSchema: "gateway",
                        principalTable: "consumer_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_route_consumer_bindings_consumers_consumer_id",
                        column: x => x.consumer_id,
                        principalSchema: "gateway",
                        principalTable: "consumers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_route_consumer_bindings_routes_route_id",
                        column: x => x.route_id,
                        principalSchema: "gateway",
                        principalTable: "routes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "tls_client_cert_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_upstream_clusters_hash_on",
                schema: "gateway",
                table: "upstream_clusters",
                sql: "hash_on IS NULL OR hash_on IN ('vars', 'header', 'cookie', 'consumer')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_upstream_clusters_health_type",
                schema: "gateway",
                table: "upstream_clusters",
                sql: "health_check_type IN ('http', 'https', 'tcp')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_upstream_clusters_lb_type",
                schema: "gateway",
                table: "upstream_clusters",
                sql: "lb_type IN ('roundrobin', 'least_conn', 'chash', 'ewma')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_upstream_clusters_scheme",
                schema: "gateway",
                table: "upstream_clusters",
                sql: "scheme IN ('http', 'https', 'grpc', 'grpcs', 'ws', 'wss', 'kafka', 'tcp', 'udp', 'tls')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_kind",
                schema: "gateway",
                table: "routes",
                sql: "kind IN ('http', 'stream')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes",
                sql: "protection IN ('bearer', 'public', 'api_key')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes",
                sql: "kind <> 'stream' OR protection = 'public'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_releases_scope",
                schema: "gateway",
                table: "releases",
                sql: "scope IN ('full', 'certificates', 'credentials')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_releases_source",
                schema: "gateway",
                table: "releases",
                sql: "source IN ('publish', 'rollback', 'acme', 'credential_sync')");

            migrationBuilder.CreateIndex(
                name: "ix_certificates_deployment_id",
                schema: "gateway",
                table: "certificates",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificates_deployment_id_name",
                schema: "gateway",
                table: "certificates",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consumer_credentials_consumer_id_revoked_at",
                schema: "gateway",
                table: "consumer_credentials",
                columns: new[] { "consumer_id", "revoked_at" });

            migrationBuilder.CreateIndex(
                name: "ix_consumer_credentials_key_hash",
                schema: "gateway",
                table: "consumer_credentials",
                column: "key_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consumer_groups_deployment_id_name",
                schema: "gateway",
                table: "consumer_groups",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_consumers_consumer_group_id",
                schema: "gateway",
                table: "consumers",
                column: "consumer_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_consumers_deployment_id_username",
                schema: "gateway",
                table: "consumers",
                columns: new[] { "deployment_id", "username" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_plugin_catalog_deployment_id",
                schema: "gateway",
                table: "plugin_catalog",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_secrets_deployment_id",
                schema: "gateway",
                table: "plugin_secrets",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_plugin_secrets_owner_kind_owner_id_field_path",
                schema: "gateway",
                table: "plugin_secrets",
                columns: new[] { "owner_kind", "owner_id", "field_path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_route_consumer_bindings_consumer_group_id",
                schema: "gateway",
                table: "route_consumer_bindings",
                column: "consumer_group_id");

            migrationBuilder.CreateIndex(
                name: "ix_route_consumer_bindings_consumer_id",
                schema: "gateway",
                table: "route_consumer_bindings",
                column: "consumer_id");

            migrationBuilder.CreateIndex(
                name: "ix_route_consumer_bindings_route_id_consumer_group_id",
                schema: "gateway",
                table: "route_consumer_bindings",
                columns: new[] { "route_id", "consumer_group_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_route_consumer_bindings_route_id_consumer_id",
                schema: "gateway",
                table: "route_consumer_bindings",
                columns: new[] { "route_id", "consumer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_snapshot_secrets_snapshot_id_kind_resource_id_field_path",
                schema: "gateway",
                table: "snapshot_secrets",
                columns: new[] { "snapshot_id", "kind", "resource_id", "field_path" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_upstream_clusters_certificates_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "tls_client_cert_id",
                principalSchema: "gateway",
                principalTable: "certificates",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_upstream_clusters_certificates_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropTable(
                name: "certificates",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "consumer_credentials",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "global_plugins",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_catalog",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "plugin_secrets",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "route_consumer_bindings",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "snapshot_secrets",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "consumers",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "consumer_groups",
                schema: "gateway");

            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_upstream_clusters_hash_on",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_upstream_clusters_health_type",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_upstream_clusters_lb_type",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_upstream_clusters_scheme",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_kind",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_releases_scope",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_releases_source",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "hash_key",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "hash_on",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "health_check_type",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "keepalive_pool_idle_timeout",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "keepalive_pool_requests",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "keepalive_pool_size",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_health_check_enabled",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_healthy_http_statuses",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_healthy_successes",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_unhealthy_http_failures",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_unhealthy_http_statuses",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_unhealthy_tcp_failures",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "passive_unhealthy_timeouts",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "retry_timeout",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "tls_ca_certs",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "tls_verify",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "warm_up_enabled",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "warm_up_min_weight_percent",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "warm_up_seconds",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "enable_websocket",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "method_scopes",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "paths",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "remote_addr",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "remote_addrs",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "server_addr",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "server_port",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "sni",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "tls_passthrough",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "traffic_split",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "vars",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "method_scopes",
                schema: "gateway",
                table: "route_policies");

            migrationBuilder.DropColumn(
                name: "scope",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "before_secrets",
                schema: "gateway",
                table: "release_steps");

            migrationBuilder.DropColumn(
                name: "after_secrets",
                schema: "gateway",
                table: "release_steps");

            migrationBuilder.DropColumn(
                name: "data_plane_url",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "plugin_catalog_hash",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "plugin_catalog_updated_at",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "stream_probe_error",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "stream_probed_at",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "stream_supported",
                schema: "control",
                table: "gateway_deployments");

            migrationBuilder.DropColumn(
                name: "snis",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "gateway",
                table: "routes");

            migrationBuilder.AlterColumn<Guid>(
                name: "upstream_cluster_id",
                schema: "gateway",
                table: "routes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "path",
                schema: "gateway",
                table: "routes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "/");

            migrationBuilder.AddColumn<string>(
                name: "path_type",
                schema: "gateway",
                table: "routes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "prefix");

            migrationBuilder.AddColumn<List<string>>(
                name: "required_scopes",
                schema: "gateway",
                table: "routes",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<string>(
                name: "required_scopes",
                schema: "gateway",
                table: "route_policies",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddCheckConstraint(
                name: "ck_upstream_clusters_lb_type",
                schema: "gateway",
                table: "upstream_clusters",
                sql: "lb_type IN ('roundrobin', 'least_conn')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_path_type",
                schema: "gateway",
                table: "routes",
                sql: "path_type IN ('exact', 'prefix')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes",
                sql: "protection IN ('bearer', 'public')");
        }
    }
}
