using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowAcmeCustomDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_certificate_issuers_directory",
                schema: "control",
                table: "certificate_issuers");

            migrationBuilder.AddCheckConstraint(
                name: "ck_certificate_issuers_directory",
                schema: "control",
                table: "certificate_issuers",
                sql: "acme_directory IN ('letsencrypt-staging', 'letsencrypt-production') OR acme_directory ~ '^https?://'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_certificate_issuers_directory",
                schema: "control",
                table: "certificate_issuers");

            migrationBuilder.AddCheckConstraint(
                name: "ck_certificate_issuers_directory",
                schema: "control",
                table: "certificate_issuers",
                sql: "acme_directory IN ('letsencrypt-staging', 'letsencrypt-production')");
        }
    }
}
