using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenamePublicProtectionToAnonymous : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes");

            // 旧值 public 在旧约束下必须先放开约束，再改数据，最后加新约束。
            migrationBuilder.Sql(
                "UPDATE gateway.routes SET protection = 'anonymous' WHERE protection = 'public';");
            migrationBuilder.Sql(
                "UPDATE gateway.route_policies SET protection = 'anonymous' WHERE protection = 'public';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes",
                sql: "protection IN ('bearer', 'anonymous', 'api_key', 'native')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes",
                sql: "kind <> 'stream' OR protection = 'anonymous'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes");

            migrationBuilder.Sql(
                "UPDATE gateway.routes SET protection = 'public' WHERE protection = 'anonymous';");
            migrationBuilder.Sql(
                "UPDATE gateway.route_policies SET protection = 'public' WHERE protection = 'anonymous';");

            // 回退保留 native：新版本已支持原生保护类型，删掉会让回退后的保存直接失败。
            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_protection",
                schema: "gateway",
                table: "routes",
                sql: "protection IN ('bearer', 'public', 'api_key', 'native')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_routes_stream_protection",
                schema: "gateway",
                table: "routes",
                sql: "kind <> 'stream' OR protection = 'public'");
        }
    }
}
