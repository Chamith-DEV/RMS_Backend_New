using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenseSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsVoided",
                table: "Expenses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                table: "Expenses",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VoidedAt",
                table: "Expenses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VoidedByStaffID",
                table: "Expenses",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_VoidedByStaffID",
                table: "Expenses",
                column: "VoidedByStaffID");

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_Staff_VoidedByStaffID",
                table: "Expenses",
                column: "VoidedByStaffID",
                principalTable: "Staff",
                principalColumn: "StaffID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_Staff_VoidedByStaffID",
                table: "Expenses");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_VoidedByStaffID",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "IsVoided",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "VoidReason",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "VoidedAt",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "VoidedByStaffID",
                table: "Expenses");
        }
    }
}
