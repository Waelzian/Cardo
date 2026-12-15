using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cardo.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReleaseControlAndObservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_releases_status",
                schema: "gateway",
                table: "releases");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancel_requested_at",
                schema: "gateway",
                table: "releases",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "retry_of",
                schema: "gateway",
                table: "releases",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_releases_retry_of",
                schema: "gateway",
                table: "releases",
                column: "retry_of");

            migrationBuilder.AddCheckConstraint(
                name: "ck_releases_status",
                schema: "gateway",
                table: "releases",
                sql: "status IN ('queued', 'applying', 'converged', 'rolled_back', 'blocked', 'inconsistent', 'cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_releases_retry_of",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropCheckConstraint(
                name: "ck_releases_status",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "cancel_requested_at",
                schema: "gateway",
                table: "releases");

            migrationBuilder.DropColumn(
                name: "retry_of",
                schema: "gateway",
                table: "releases");

            migrationBuilder.AddCheckConstraint(
                name: "ck_releases_status",
                schema: "gateway",
                table: "releases",
                sql: "status IN ('queued', 'applying', 'converged', 'rolled_back', 'blocked', 'inconsistent')");
        }
    }
}
