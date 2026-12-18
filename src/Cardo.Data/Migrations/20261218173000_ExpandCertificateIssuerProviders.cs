using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>扩展证书签发配置的提供商枚举：增加 dnspod、route53、webhook 与 http01。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261218173000_ExpandCertificateIssuerProviders")]
    public partial class ExpandCertificateIssuerProviders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE control.certificate_issuers
                    DROP CONSTRAINT IF EXISTS ck_certificate_issuers_provider;
                ALTER TABLE control.certificate_issuers
                    ADD CONSTRAINT ck_certificate_issuers_provider
                    CHECK (provider IN ('cloudflare', 'aliyun', 'dnspod', 'route53', 'webhook', 'http01'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE control.certificate_issuers
                    DROP CONSTRAINT IF EXISTS ck_certificate_issuers_provider;
                ALTER TABLE control.certificate_issuers
                    ADD CONSTRAINT ck_certificate_issuers_provider
                    CHECK (provider IN ('cloudflare', 'aliyun'));
                """);
        }
    }
}
