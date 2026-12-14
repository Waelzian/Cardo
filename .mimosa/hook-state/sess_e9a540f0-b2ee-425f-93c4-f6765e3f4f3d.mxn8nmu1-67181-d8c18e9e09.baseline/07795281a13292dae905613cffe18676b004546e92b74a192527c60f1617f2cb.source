using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations.Idp
{
    /// <inheritdoc />
    public partial class CertificatePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT r.id, p
                FROM identity.roles r
                CROSS JOIN unnest(ARRAY['certificates.read']) AS p
                WHERE r.normalized_name IN ('PLATFORM-VIEWER', 'PLATFORM-APPROVER', 'PLATFORM-AUDITOR')
                ON CONFLICT DO NOTHING;

                INSERT INTO identity.role_permissions (role_id, permission)
                SELECT r.id, p
                FROM identity.roles r
                CROSS JOIN unnest(ARRAY['certificates.read', 'certificates.write']) AS p
                WHERE r.normalized_name = 'PLATFORM-OPERATOR'
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM identity.role_permissions
                WHERE permission LIKE 'certificates.%'
                  AND role_id IN (
                      SELECT id FROM identity.roles
                      WHERE normalized_name IN (
                          'PLATFORM-VIEWER', 'PLATFORM-APPROVER', 'PLATFORM-AUDITOR', 'PLATFORM-OPERATOR'));
                """);
        }
    }
}
