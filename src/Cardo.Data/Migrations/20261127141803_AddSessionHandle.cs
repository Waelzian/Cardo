using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionHandle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // sid 继续作为主键与 Cookie 值；handle 只用于对外展示与撤销，避免仅凭列表权限接管会话。
            migrationBuilder.Sql("""
                ALTER TABLE identity.sessions ADD COLUMN handle uuid;
                UPDATE identity.sessions SET handle = gen_random_uuid() WHERE handle IS NULL;
                ALTER TABLE identity.sessions ALTER COLUMN handle SET NOT NULL;
                ALTER TABLE identity.sessions ADD CONSTRAINT ux_sessions_handle UNIQUE (handle);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE identity.sessions DROP CONSTRAINT ux_sessions_handle;
                ALTER TABLE identity.sessions DROP COLUMN handle;
                """);
        }
    }
}
