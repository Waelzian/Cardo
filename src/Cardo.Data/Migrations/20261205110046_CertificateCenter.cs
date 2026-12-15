using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class CertificateCenter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 证书改为平台级资产：旧部署级证书/订单/提醒表按决策不迁移，直接重建。
            migrationBuilder.DropForeignKey(
                name: "fk_upstream_clusters_certificates_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropForeignKey(
                name: "fk_certificate_orders_gateway_certificates_certificate_id",
                schema: "gateway",
                table: "certificate_orders");

            migrationBuilder.DropForeignKey(
                name: "fk_certificates_gateway_deployments_deployment_id",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropTable(
                name: "certificate_alert_states",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "certificate_orders",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "certificates",
                schema: "gateway");

            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.CreateTable(
                name: "certificates",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pairs = table.Column<string>(type: "jsonb", nullable: false),
                    material_version = table.Column<int>(type: "integer", nullable: false),
                    acme_issuer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acme_domains = table.Column<List<string>>(type: "text[]", nullable: false),
                    auto_renew = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.CheckConstraint("ck_certificates_source", "source IN ('manual', 'acme')");
                    table.CheckConstraint(
                        "ck_certificates_status",
                        "status IN ('pending', 'issuing', 'issued', 'failed', 'expiring', 'expired')");
                    table.ForeignKey(
                        name: "fk_certificates_certificate_issuers_acme_issuer_id",
                        column: x => x.acme_issuer_id,
                        principalSchema: "control",
                        principalTable: "certificate_issuers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "certificate_orders",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    renewal = table.Column<bool>(type: "boolean", nullable: false),
                    order_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    domains = table.Column<List<string>>(type: "text[]", nullable: false),
                    dns_records = table.Column<string>(type: "jsonb", nullable: false),
                    certificate_key_ciphertext = table.Column<string>(type: "text", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    last_polled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_orders", x => x.id);
                    table.CheckConstraint(
                        "ck_certificate_orders_status",
                        "status IN ('pending', 'ready', 'processing', 'valid', 'completed', 'failed')");
                    table.CheckConstraint(
                        "ck_certificate_orders_stage",
                        "stage IN ('order_created', 'dns_created', 'dns_ready', 'challenge_valid',"
                        + " 'ready_to_finalize', 'finalized', 'downloading', 'completed', 'failed')");
                    table.ForeignKey(
                        name: "fk_certificate_orders_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "control",
                        principalTable: "certificates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "certificate_bindings",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    usage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    snis = table.Column<List<string>>(type: "text[]", nullable: false),
                    ssl_protocols = table.Column<List<string>>(type: "text[]", nullable: false),
                    client_ca = table.Column<string>(type: "text", nullable: true),
                    client_depth = table.Column<int>(type: "integer", nullable: false),
                    material_version = table.Column<int>(type: "integer", nullable: false),
                    applied_material_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sync_release_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_bindings", x => x.id);
                    table.CheckConstraint("ck_certificate_bindings_server_sni", "usage <> 'server' OR cardinality(snis) > 0");
                    table.CheckConstraint("ck_certificate_bindings_status", "status IN ('pending', 'syncing', 'applied', 'failed', 'blocked')");
                    table.CheckConstraint("ck_certificate_bindings_usage", "usage IN ('server', 'client')");
                    table.ForeignKey(
                        name: "fk_certificate_bindings_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "control",
                        principalTable: "certificates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_certificate_bindings_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_certificates_name",
                schema: "control",
                table: "certificates",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificates_acme_issuer_id",
                schema: "control",
                table: "certificates",
                column: "acme_issuer_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificates_source_auto_renew_expires_at",
                schema: "control",
                table: "certificates",
                columns: new[] { "source", "auto_renew", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_orders_certificate_id_created_at",
                schema: "control",
                table: "certificate_orders",
                columns: new[] { "certificate_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_orders_certificate_id",
                schema: "control",
                table: "certificate_orders",
                column: "certificate_id",
                unique: true,
                filter: "status NOT IN ('completed', 'failed')");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_certificate_id",
                schema: "gateway",
                table: "certificate_bindings",
                column: "certificate_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_deployment_id",
                schema: "gateway",
                table: "certificate_bindings",
                column: "deployment_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_deployment_id_certificate_id_usage",
                schema: "gateway",
                table: "certificate_bindings",
                columns: new[] { "deployment_id", "certificate_id", "usage" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_deployment_id_name",
                schema: "gateway",
                table: "certificate_bindings",
                columns: new[] { "deployment_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_certificate_bindings_status",
                schema: "gateway",
                table: "certificate_bindings",
                column: "status");

            migrationBuilder.AddColumn<Guid>(
                name: "tls_client_cert_binding_id",
                schema: "gateway",
                table: "upstream_clusters",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_tls_client_cert_binding_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "tls_client_cert_binding_id");

            migrationBuilder.AddForeignKey(
                name: "fk_upstream_clusters_certificate_bindings_tls_client_cert_bind",
                schema: "gateway",
                table: "upstream_clusters",
                column: "tls_client_cert_binding_id",
                principalSchema: "gateway",
                principalTable: "certificate_bindings",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_upstream_clusters_certificate_bindings_tls_client_cert_bind",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropIndex(
                name: "ix_upstream_clusters_tls_client_cert_binding_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropColumn(
                name: "tls_client_cert_binding_id",
                schema: "gateway",
                table: "upstream_clusters");

            migrationBuilder.DropTable(
                name: "certificate_bindings",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "certificate_orders",
                schema: "control");

            migrationBuilder.DropTable(
                name: "certificates",
                schema: "control");

            migrationBuilder.AddColumn<Guid>(
                name: "tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters",
                type: "uuid",
                nullable: true);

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
                    acme_issuer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acme_domains = table.Column<List<string>>(type: "text[]", nullable: false),
                    auto_renew = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    not_before = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sync_release_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.ForeignKey(
                        name: "fk_certificates_gateway_deployments_deployment_id",
                        column: x => x.deployment_id,
                        principalSchema: "control",
                        principalTable: "gateway_deployments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "certificate_orders",
                schema: "gateway",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deployment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    renewal = table.Column<bool>(type: "boolean", nullable: false),
                    order_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    domains = table.Column<List<string>>(type: "text[]", nullable: false),
                    dns_records = table.Column<string>(type: "jsonb", nullable: false),
                    certificate_key_ciphertext = table.Column<string>(type: "text", nullable: true),
                    last_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    last_polled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_certificate_orders_gateway_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "gateway",
                        principalTable: "certificates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_upstream_clusters_tls_client_cert_id",
                schema: "gateway",
                table: "upstream_clusters",
                column: "tls_client_cert_id");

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
    }
}
