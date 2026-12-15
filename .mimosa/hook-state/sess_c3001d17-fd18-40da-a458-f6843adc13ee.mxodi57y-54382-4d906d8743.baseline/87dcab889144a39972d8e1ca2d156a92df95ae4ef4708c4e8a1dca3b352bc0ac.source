using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGatewayAcme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "acme_domains",
                schema: "gateway",
                table: "certificates",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<Guid>(
                name: "acme_issuer_id",
                schema: "gateway",
                table: "certificates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "auto_renew",
                schema: "gateway",
                table: "certificates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "certificate_issuers",
                schema: "control",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    acme_directory = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    account_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    renewal_lead_days = table.Column<int>(type: "integer", nullable: false),
                    provider_credentials_ciphertext = table.Column<string>(type: "text", nullable: false),
                    account_key_ciphertext = table.Column<string>(type: "text", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_certificate_issuers", x => x.id);
                    table.CheckConstraint("ck_certificate_issuers_directory", "acme_directory IN ('letsencrypt-staging', 'letsencrypt-production')");
                    table.CheckConstraint("ck_certificate_issuers_provider", "provider IN ('cloudflare', 'aliyun')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_certificates_acme_issuer_id",
                schema: "gateway",
                table: "certificates",
                column: "acme_issuer_id");

            migrationBuilder.CreateIndex(
                name: "ix_certificates_source_auto_renew_expires_at",
                schema: "gateway",
                table: "certificates",
                columns: new[] { "source", "auto_renew", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_certificate_issuers_name",
                schema: "control",
                table: "certificate_issuers",
                column: "name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_certificates_certificate_issuers_acme_issuer_id",
                schema: "gateway",
                table: "certificates",
                column: "acme_issuer_id",
                principalSchema: "control",
                principalTable: "certificate_issuers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_certificates_certificate_issuers_acme_issuer_id",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropTable(
                name: "certificate_issuers",
                schema: "control");

            migrationBuilder.DropIndex(
                name: "ix_certificates_acme_issuer_id",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropIndex(
                name: "ix_certificates_source_auto_renew_expires_at",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropColumn(
                name: "acme_domains",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropColumn(
                name: "acme_issuer_id",
                schema: "gateway",
                table: "certificates");

            migrationBuilder.DropColumn(
                name: "auto_renew",
                schema: "gateway",
                table: "certificates");
        }
    }
}
