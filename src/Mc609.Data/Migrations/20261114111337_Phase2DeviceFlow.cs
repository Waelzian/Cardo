using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase2DeviceFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE identity.device_codes
                    ADD COLUMN IF NOT EXISTS granted_scope character varying(2048),
                    ADD COLUMN IF NOT EXISTS offline_access_granted boolean NOT NULL DEFAULT false;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE identity.device_codes
                    DROP COLUMN IF EXISTS granted_scope,
                    DROP COLUMN IF EXISTS offline_access_granted;
                """);
        }
    }
}
