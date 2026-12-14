using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCashierShifts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ShiftID",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashierShifts",
                columns: table => new
                {
                    ShiftID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StaffID = table.Column<int>(type: "int", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OpeningCash = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    ClosingCash = table.Column<decimal>(type: "decimal(10,2)", nullable: true),
                    ExpectedCash = table.Column<decimal>(type: "decimal(10,2)", nullable: true),
                    CashDifference = table.Column<decimal>(type: "decimal(10,2)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashierShifts", x => x.ShiftID);
                    table.ForeignKey(
                        name: "FK_CashierShifts_Staff_StaffID",
                        column: x => x.StaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashMovements",
                columns: table => new
                {
                    CashMovementID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShiftID = table.Column<int>(type: "int", nullable: false),
                    RecordedByStaffID = table.Column<int>(type: "int", nullable: false),
                    Direction = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashMovements", x => x.CashMovementID);
                    table.ForeignKey(
                        name: "FK_CashMovements_CashierShifts_ShiftID",
                        column: x => x.ShiftID,
                        principalTable: "CashierShifts",
                        principalColumn: "ShiftID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashMovements_Staff_RecordedByStaffID",
                        column: x => x.RecordedByStaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_ShiftID",
                table: "Payments",
                column: "ShiftID");

            migrationBuilder.CreateIndex(
                name: "IX_CashierShifts_StaffID",
                table: "CashierShifts",
                column: "StaffID");

            migrationBuilder.CreateIndex(
                name: "IX_CashMovements_RecordedByStaffID",
                table: "CashMovements",
                column: "RecordedByStaffID");

            migrationBuilder.CreateIndex(
                name: "IX_CashMovements_ShiftID",
                table: "CashMovements",
                column: "ShiftID");

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_CashierShifts_ShiftID",
                table: "Payments",
                column: "ShiftID",
                principalTable: "CashierShifts",
                principalColumn: "ShiftID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_CashierShifts_ShiftID",
                table: "Payments");

            migrationBuilder.DropTable(
                name: "CashMovements");

            migrationBuilder.DropTable(
                name: "CashierShifts");

            migrationBuilder.DropIndex(
                name: "IX_Payments_ShiftID",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ShiftID",
                table: "Payments");
        }
    }
}
