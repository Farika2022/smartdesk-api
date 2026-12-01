using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SmartDesk.Api.Migrations
{
    /// <inheritdoc />
    public partial class PerVisitorDemoSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10001);

            migrationBuilder.DeleteData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10002);

            migrationBuilder.DeleteData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10003);

            // Complaints submitted through the old shared demo customer go with it,
            // so they don't linger in the staff view without an owner.
            migrationBuilder.Sql("""DELETE FROM "Tickets" WHERE "CustomerUserId" = 2;""");

            migrationBuilder.DeleteData(
                table: "Users",
                keyColumn: "Id",
                keyValue: 2);

            migrationBuilder.CreateTable(
                name: "DemoSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "text", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Visits = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoSessions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DemoSessions_Key",
                table: "DemoSessions",
                column: "Key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemoSessions");

            migrationBuilder.InsertData(
                table: "Tickets",
                columns: new[] { "Id", "AiUrgency", "Category", "CreatedAt", "Customer", "CustomerUserId", "Email", "Status", "Subject", "SuggestedReply", "Urgency", "UrgencyRaisedByCustomer" },
                values: new object[,]
                {
                    { 10001, null, null, new DateTime(2026, 7, 10, 8, 23, 0, 0, DateTimeKind.Utc), "Lars Nielsen", 2, "lars@example.com", "open", "Front wheel is making a grinding noise", null, "HIGH", false },
                    { 10002, null, null, new DateTime(2026, 7, 11, 10, 5, 0, 0, DateTimeKind.Utc), "Sofia Berg", 2, "sofia@example.com", "open", "Invoice shows wrong VAT amount", null, "LOW", false },
                    { 10003, null, null, new DateTime(2026, 7, 12, 14, 30, 0, 0, DateTimeKind.Utc), "Mikkel Holm", 2, "mikkel@example.com", "completed", "Battery not charging past 40 percent", null, "MEDIUM", false }
                });

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "Email", "IsDemo", "Name", "PasswordHash", "Role" },
                values: new object[] { 2, "demo.customer@smartdesk.local", true, "Demo Customer", "!", "customer" });
        }
    }
}
