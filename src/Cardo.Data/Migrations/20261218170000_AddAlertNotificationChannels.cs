using Cardo.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <summary>新增平台告警多渠道通知目标表。</summary>
    [DbContext(typeof(CardoDbContext))]
    [Migration("20261218170000_AddAlertNotificationChannels")]
    public partial class AddAlertNotificationChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(name: "platform");

            migrationBuilder.CreateTable(
                name: "alert_notification_channels",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    min_severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    notify_on_resolved = table.Column<bool>(type: "boolean", nullable: false),
                    encrypted_url = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: false),
                    url_hint = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    encrypted_secret = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    last_tested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_test_ok = table.Column<bool>(type: "boolean", nullable: true),
                    last_test_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_notification_channels", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alert_notification_channels_name",
                schema: "platform",
                table: "alert_notification_channels",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_notification_channels",
                schema: "platform");
        }
    }
}
