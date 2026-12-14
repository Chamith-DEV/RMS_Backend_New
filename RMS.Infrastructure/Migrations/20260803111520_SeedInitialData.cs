using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeedInitialData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "MenuCategories",
                columns: new[] { "CategoryID", "Name" },
                values: new object[,]
                {
                    { 1, "Starters" },
                    { 2, "Mains" },
                    { 3, "Beverages" }
                });

            migrationBuilder.InsertData(
                table: "RestaurantTables",
                columns: new[] { "TableID", "Section", "Status", "TableNumber" },
                values: new object[,]
                {
                    { 1, "Main Hall", 0, "T1" },
                    { 2, "Main Hall", 0, "T2" },
                    { 3, "Outdoor", 0, "T3" }
                });

            migrationBuilder.InsertData(
                table: "Roles",
                columns: new[] { "RoleID", "RoleName" },
                values: new object[,]
                {
                    { 1, "Admin" },
                    { 2, "Cashier" },
                    { 3, "Waiter" },
                    { 4, "Kitchen Staff" }
                });

            migrationBuilder.InsertData(
                table: "MenuItems",
                columns: new[] { "MenuItemID", "CategoryID", "Description", "IsAvailable", "Name", "Price", "Station" },
                values: new object[,]
                {
                    { 1, 2, null, true, "Chicken Fried Rice", 850.00m, 0 },
                    { 2, 2, null, true, "Grilled Fish", 1200.00m, 0 },
                    { 3, 3, null, true, "Iced Tea", 350.00m, 1 }
                });

            migrationBuilder.InsertData(
                table: "Staff",
                columns: new[] { "StaffID", "Email", "IsActive", "Name", "PasswordHash", "Phone", "RoleID", "Username" },
                values: new object[,]
                {
                    { 1, null, true, "Admin User", "$2a$12$Xx8qAELf3P4Ze2ISSV7Y3usp37gSCVsXASRKTYmoXdaKHLhnhbO96", null, 1, "admin" },
                    { 2, null, true, "Cashier User", "$2a$12$eGaf3KtVv4f4v9ihDk96puHIZebxanU0xlYxMjNyVjzwT2WgqaV06", null, 2, "cashier" },
                    { 3, null, true, "Waiter User", "$2a$12$Nyj8pZkl9TEesu7hsoUWx.3h4r1nKyRcGYrh98X4SmltgWCYhH2iS", null, 3, "waiter" },
                    { 4, null, true, "Kitchen User", "$2a$12$PCTKqFHejeqmAWtz.XNxV.H.D2o./Ho4HAugvbi9xduQuMiX/dtWa", null, 4, "kitchen" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "MenuCategories",
                keyColumn: "CategoryID",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "MenuItems",
                keyColumn: "MenuItemID",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "MenuItems",
                keyColumn: "MenuItemID",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "MenuItems",
                keyColumn: "MenuItemID",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "RestaurantTables",
                keyColumn: "TableID",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "RestaurantTables",
                keyColumn: "TableID",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "RestaurantTables",
                keyColumn: "TableID",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Staff",
                keyColumn: "StaffID",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "Staff",
                keyColumn: "StaffID",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "Staff",
                keyColumn: "StaffID",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Staff",
                keyColumn: "StaffID",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "MenuCategories",
                keyColumn: "CategoryID",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "MenuCategories",
                keyColumn: "CategoryID",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Roles",
                keyColumn: "RoleID",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "Roles",
                keyColumn: "RoleID",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "Roles",
                keyColumn: "RoleID",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "Roles",
                keyColumn: "RoleID",
                keyValue: 4);
        }
    }
}
