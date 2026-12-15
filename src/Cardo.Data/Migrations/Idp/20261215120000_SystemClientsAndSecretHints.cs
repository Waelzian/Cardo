using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations.Idp
{
    [DbContext(typeof(IdpDbContext))]
    [Migration("20261215120000_SystemClientsAndSecretHints")]
    public partial class SystemClientsAndSecretHints : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_system",
                schema: "oidc",
                table: "clients",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // 旧密钥提示保存了明文前缀，统一改为不可还原的占位值。
            migrationBuilder.Sql("UPDATE oidc.client_secrets SET hint = '••••' WHERE hint <> '••••';");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_system",
                schema: "oidc",
                table: "clients");
        }
    }
}
