using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mc609.Data.Migrations
{
    /// <inheritdoc />
    public partial class Phase4AuditFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // identity.access_tokens 由 Dapper 独占写入、EF 不映射，
            // 因此约束用原始 SQL 追加：用户令牌必须携带会话 sid，
            // 防止数据异常行绕过网关换票的会话撤销校验。
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_constraint WHERE conname = 'ck_access_tokens_principal'
                    ) THEN
                        ALTER TABLE identity.access_tokens
                            ADD CONSTRAINT ck_access_tokens_principal
                            CHECK (NOT (user_id IS NOT NULL AND sid IS NULL));
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE identity.access_tokens DROP CONSTRAINT IF EXISTS ck_access_tokens_principal;");
        }
    }
}
