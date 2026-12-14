using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RestrictHistoryDeletes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DineInOrders_RestaurantTables_TableID",
                table: "DineInOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_MenuItems_MenuCategories_CategoryID",
                table: "MenuItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_MenuItems_MenuItemID",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_Customers_CustomerID",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_RestaurantTables_TableID",
                table: "Reservations");

            migrationBuilder.AddForeignKey(
                name: "FK_DineInOrders_RestaurantTables_TableID",
                table: "DineInOrders",
                column: "TableID",
                principalTable: "RestaurantTables",
                principalColumn: "TableID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItems_MenuCategories_CategoryID",
                table: "MenuItems",
                column: "CategoryID",
                principalTable: "MenuCategories",
                principalColumn: "CategoryID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_MenuItems_MenuItemID",
                table: "OrderItems",
                column: "MenuItemID",
                principalTable: "MenuItems",
                principalColumn: "MenuItemID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_Customers_CustomerID",
                table: "Reservations",
                column: "CustomerID",
                principalTable: "Customers",
                principalColumn: "CustomerID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_RestaurantTables_TableID",
                table: "Reservations",
                column: "TableID",
                principalTable: "RestaurantTables",
                principalColumn: "TableID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DineInOrders_RestaurantTables_TableID",
                table: "DineInOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_MenuItems_MenuCategories_CategoryID",
                table: "MenuItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_MenuItems_MenuItemID",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_Customers_CustomerID",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_RestaurantTables_TableID",
                table: "Reservations");

            migrationBuilder.AddForeignKey(
                name: "FK_DineInOrders_RestaurantTables_TableID",
                table: "DineInOrders",
                column: "TableID",
                principalTable: "RestaurantTables",
                principalColumn: "TableID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItems_MenuCategories_CategoryID",
                table: "MenuItems",
                column: "CategoryID",
                principalTable: "MenuCategories",
                principalColumn: "CategoryID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_MenuItems_MenuItemID",
                table: "OrderItems",
                column: "MenuItemID",
                principalTable: "MenuItems",
                principalColumn: "MenuItemID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_Customers_CustomerID",
                table: "Reservations",
                column: "CustomerID",
                principalTable: "Customers",
                principalColumn: "CustomerID",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_RestaurantTables_TableID",
                table: "Reservations",
                column: "TableID",
                principalTable: "RestaurantTables",
                principalColumn: "TableID",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
