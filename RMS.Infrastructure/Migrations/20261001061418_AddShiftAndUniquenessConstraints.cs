using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShiftAndUniquenessConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CashierShifts_StaffID",
                table: "CashierShifts");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Customers",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<int>(
                name: "ClosedByStaffID",
                table: "CashierShifts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxSettings_IsActive",
                table: "TaxSettings",
                column: "IsActive",
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_Phone",
                table: "Customers",
                column: "Phone",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashierShifts_ClosedByStaffID",
                table: "CashierShifts",
                column: "ClosedByStaffID");

            migrationBuilder.CreateIndex(
                name: "IX_CashierShifts_StaffID",
                table: "CashierShifts",
                column: "StaffID",
                unique: true,
                filter: "[Status] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_CashierShifts_Staff_ClosedByStaffID",
                table: "CashierShifts",
                column: "ClosedByStaffID",
                principalTable: "Staff",
                principalColumn: "StaffID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CashierShifts_Staff_ClosedByStaffID",
                table: "CashierShifts");

            migrationBuilder.DropIndex(
                name: "IX_TaxSettings_IsActive",
                table: "TaxSettings");

            migrationBuilder.DropIndex(
                name: "IX_Customers_Phone",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_CashierShifts_ClosedByStaffID",
                table: "CashierShifts");

            migrationBuilder.DropIndex(
                name: "IX_CashierShifts_StaffID",
                table: "CashierShifts");

            migrationBuilder.DropColumn(
                name: "ClosedByStaffID",
                table: "CashierShifts");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Customers",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.CreateIndex(
                name: "IX_CashierShifts_StaffID",
                table: "CashierShifts",
                column: "StaffID");
        }
    }
}
