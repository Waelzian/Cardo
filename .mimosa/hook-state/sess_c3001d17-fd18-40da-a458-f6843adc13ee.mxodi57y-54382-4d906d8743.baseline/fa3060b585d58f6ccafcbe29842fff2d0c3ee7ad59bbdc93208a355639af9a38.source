using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class NativeConsumerCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_consumer_credentials_key_hash",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.AddColumn<string>(
                name: "consumer_schema",
                schema: "gateway",
                table: "plugin_catalog",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "type",
                schema: "gateway",
                table: "consumer_credentials",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "key-auth");

            migrationBuilder.AddColumn<string>(
                name: "config",
                schema: "gateway",
                table: "consumer_credentials",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "identifier",
                schema: "gateway",
                table: "consumer_credentials",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.RenameColumn(
                name: "key_prefix",
                schema: "gateway",
                table: "consumer_credentials",
                newName: "secret_prefix");

            migrationBuilder.RenameColumn(
                name: "key_hash",
                schema: "gateway",
                table: "consumer_credentials",
                newName: "identity_hash");

            migrationBuilder.CreateTable(
                name: "consumer_credential_secrets",
                schema: "gateway",
                columns: table => new
                {
                    credential_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_path = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ciphertext = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_consumer_credential_secrets", x => new { x.credential_id, x.field_path });
                    table.ForeignKey(
                        name: "fk_consumer_credential_secrets_consumer_credentials_credential",
                        column: x => x.credential_id,
                        principalSchema: "gateway",
                        principalTable: "consumer_credentials",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            // 旧 API Key 密文迁到通用密文表，迁移完成后删除旧列。
            migrationBuilder.Sql(
                "INSERT INTO gateway.consumer_credential_secrets (credential_id, field_path, ciphertext, updated_at) "
                + "SELECT id, 'plugins.key-auth.key', key_ciphertext, updated_at FROM gateway.consumer_credentials;");

            migrationBuilder.DropColumn(
                name: "key_ciphertext",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.CreateIndex(
                name: "ix_consumer_credentials_consumer_id_type",
                schema: "gateway",
                table: "consumer_credentials",
                columns: new[] { "consumer_id", "type" });

            migrationBuilder.CreateIndex(
                name: "ix_consumer_credentials_identity_hash",
                schema: "gateway",
                table: "consumer_credentials",
                column: "identity_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "key_ciphertext",
                schema: "gateway",
                table: "consumer_credentials",
                type: "text",
                nullable: false,
                defaultValue: "");

            // 非 key-auth 凭据无法回退到旧模型；只恢复 key-auth 的密文。
            migrationBuilder.Sql(
                "UPDATE gateway.consumer_credentials c "
                + "SET key_ciphertext = s.ciphertext "
                + "FROM gateway.consumer_credential_secrets s "
                + "WHERE s.credential_id = c.id AND s.field_path = 'plugins.key-auth.key';");

            migrationBuilder.DropTable(
                name: "consumer_credential_secrets",
                schema: "gateway");

            migrationBuilder.DropIndex(
                name: "ix_consumer_credentials_consumer_id_type",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.DropIndex(
                name: "ix_consumer_credentials_identity_hash",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.DropColumn(
                name: "consumer_schema",
                schema: "gateway",
                table: "plugin_catalog");

            migrationBuilder.DropColumn(
                name: "config",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.DropColumn(
                name: "identifier",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.RenameColumn(
                name: "secret_prefix",
                schema: "gateway",
                table: "consumer_credentials",
                newName: "key_prefix");

            migrationBuilder.RenameColumn(
                name: "identity_hash",
                schema: "gateway",
                table: "consumer_credentials",
                newName: "key_hash");

            migrationBuilder.DropColumn(
                name: "type",
                schema: "gateway",
                table: "consumer_credentials");

            migrationBuilder.CreateIndex(
                name: "ix_consumer_credentials_key_hash",
                schema: "gateway",
                table: "consumer_credentials",
                column: "key_hash",
                unique: true);
        }
    }
}
