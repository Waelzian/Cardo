using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCertificateLifecycleOrderRecoveryAndAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "acme_directory",
                schema: "control",
                table: "certificate_issuers",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.CreateTable(
                name: "certificate_alert_states",
                schema: "gateway",
                columns: table => new
                {
                    certificate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alerted_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    alerted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_alert_states", x => x.certificate_id);
                    table.ForeignKey(
                        name: "fk_certificate_alert_states_gateway_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "gateway",
                        principalTable: "certificates",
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
                    table.CheckConstraint("ck_certificate_orders_stage", "stage IN ('order_created', 'dns_created', 'dns_ready', 'challenge_valid', 'ready_to_finalize', 'finalized', 'downloading', 'completed', 'failed')");
                    table.CheckConstraint("ck_certificate_orders_status", "status IN ('pending', 'ready', 'processing', 'valid', 'completed', 'failed')");
                    table.ForeignKey(
                        name: "fk_certificate_orders_gateway_certificates_certificate_id",
                        column: x => x.certificate_id,
                        principalSchema: "gateway",
                        principalTable: "certificates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_orders_certificate_id",
                schema: "gateway",
                table: "certificate_orders",
                column: "certificate_id",
                unique: true,
                filter: "status NOT IN ('completed', 'failed')");

            migrationBuilder.CreateIndex(
                name: "ix_certificate_orders_certificate_id_created_at",
                schema: "gateway",
                table: "certificate_orders",
                columns: new[] { "certificate_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "certificate_alert_states",
                schema: "gateway");

            migrationBuilder.DropTable(
                name: "certificate_orders",
                schema: "gateway");

            migrationBuilder.AlterColumn<string>(
                name: "acme_directory",
                schema: "control",
                table: "certificate_issuers",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(255)",
                oldMaxLength: 255);
        }
    }
}
