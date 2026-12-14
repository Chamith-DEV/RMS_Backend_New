using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddServerPrinting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BarPrinterName",
                table: "RestaurantSettings",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitchenPrinterName",
                table: "RestaurantSettings",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PrintFromServer",
                table: "RestaurantSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptPrinterName",
                table: "RestaurantSettings",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PrintJobs",
                columns: table => new
                {
                    PrintJobID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Target = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    KOTID = table.Column<int>(type: "int", nullable: true),
                    PaymentID = table.Column<int>(type: "int", nullable: true),
                    IsReprint = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MayBePrinted = table.Column<bool>(type: "bit", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    QueuedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClaimedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RequestedByStaffID = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrintJobs", x => x.PrintJobID);
                    table.ForeignKey(
                        name: "FK_PrintJobs_KitchenTickets_KOTID",
                        column: x => x.KOTID,
                        principalTable: "KitchenTickets",
                        principalColumn: "KOTID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrintJobs_Payments_PaymentID",
                        column: x => x.PaymentID,
                        principalTable: "Payments",
                        principalColumn: "PaymentID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "RestaurantSettings",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "BarPrinterName", "KitchenPrinterName", "PrintFromServer", "ReceiptPrinterName" },
                values: new object[] { null, null, false, null });

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_CreatedAt",
                table: "PrintJobs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_KOTID",
                table: "PrintJobs",
                column: "KOTID");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_PaymentID",
                table: "PrintJobs",
                column: "PaymentID");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_Status",
                table: "PrintJobs",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_Type_KOTID",
                table: "PrintJobs",
                columns: new[] { "Type", "KOTID" },
                unique: true,
                filter: "[KOTID] IS NOT NULL AND [IsReprint] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_Type_PaymentID",
                table: "PrintJobs",
                columns: new[] { "Type", "PaymentID" },
                unique: true,
                filter: "[PaymentID] IS NOT NULL AND [IsReprint] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PrintJobs");

            migrationBuilder.DropColumn(
                name: "BarPrinterName",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "KitchenPrinterName",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "PrintFromServer",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "ReceiptPrinterName",
                table: "RestaurantSettings");
        }
    }
}
