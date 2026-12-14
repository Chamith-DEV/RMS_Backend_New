using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRestaurantSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RestaurantSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    KitchenMode = table.Column<int>(type: "int", nullable: false),
                    AutoPrintKot = table.Column<bool>(type: "bit", nullable: false),
                    AutoPrintReceipt = table.Column<bool>(type: "bit", nullable: false),
                    RestaurantName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ReceiptFormat = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    KotFormat = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByStaffID = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RestaurantSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RestaurantSettings_Staff_UpdatedByStaffID",
                        column: x => x.UpdatedByStaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "RestaurantSettings",
                columns: new[] { "Id", "AutoPrintKot", "AutoPrintReceipt", "KitchenMode", "KotFormat", "ReceiptFormat", "RestaurantName", "UpdatedAt", "UpdatedByStaffID" },
                values: new object[] { 1, false, false, 0, "Thermal80mm", "Thermal80mm", "My Restaurant", null, null });

            migrationBuilder.CreateIndex(
                name: "IX_RestaurantSettings_UpdatedByStaffID",
                table: "RestaurantSettings",
                column: "UpdatedByStaffID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RestaurantSettings");
        }
    }
}
