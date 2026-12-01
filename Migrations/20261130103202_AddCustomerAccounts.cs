using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartDesk.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Users",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "AiUrgency",
                table: "Tickets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CustomerUserId",
                table: "Tickets",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UrgencyRaisedByCustomer",
                table: "Tickets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10001,
                columns: new[] { "AiUrgency", "CustomerUserId", "UrgencyRaisedByCustomer" },
                values: new object[] { null, 2, false });

            migrationBuilder.UpdateData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10002,
                columns: new[] { "AiUrgency", "CustomerUserId", "UrgencyRaisedByCustomer" },
                values: new object[] { null, 2, false });

            migrationBuilder.UpdateData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10003,
                columns: new[] { "AiUrgency", "CustomerUserId", "Status", "UrgencyRaisedByCustomer" },
                values: new object[] { null, 2, "completed", false });

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: 1,
                column: "Name",
                value: "Support Staff");

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "Email", "Name", "PasswordHash", "Role" },
                values: new object[] { 2, "customer@smartdesk.com", "Demo Customer", "$2b$12$A.3RKBS0s/IlMceFJOGoPOdxdwPhbM.RFs7yHfuXJKFQE1jYmRkgu", "customer" });

            // "resolved" is replaced by "completed" for every ticket, not just the seeded ones.
            migrationBuilder.Sql("""UPDATE "Tickets" SET "Status" = 'completed' WHERE "Status" = 'resolved';""");

            // Seeded users have explicit ids, which do not advance the identity counter.
            // Without this, the first customer sign-up would try id 1 and fail.
            migrationBuilder.Sql("""SELECT setval(pg_get_serial_sequence('"Users"', 'Id'), (SELECT MAX("Id") FROM "Users"));""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""UPDATE "Tickets" SET "Status" = 'resolved' WHERE "Status" = 'completed';""");
            migrationBuilder.Sql("""UPDATE "Tickets" SET "Status" = 'open' WHERE "Status" = 'processing';""");

            migrationBuilder.DeleteData(
                table: "Users",
                keyColumn: "Id",
                keyValue: 2);

            migrationBuilder.DropColumn(
                name: "Name",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "AiUrgency",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "CustomerUserId",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "UrgencyRaisedByCustomer",
                table: "Tickets");

            migrationBuilder.UpdateData(
                table: "Tickets",
                keyColumn: "Id",
                keyValue: 10003,
                column: "Status",
                value: "resolved");
        }
    }
}
