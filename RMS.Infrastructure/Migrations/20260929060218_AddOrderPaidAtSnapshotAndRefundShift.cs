using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPaidAtSnapshotAndRefundShift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ShiftID",
                table: "Refunds",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemDiscountTotal",
                table: "Orders",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OrderDiscountTotal",
                table: "Orders",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReservationFee",
                table: "Orders",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Subtotal",
                table: "Orders",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxAmount",
                table: "Orders",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxRate",
                table: "Orders",
                type: "decimal(5,2)",
                nullable: true);

            // Backfill PaidAt for orders that are fully paid.
            // PaymentStatus is stored as int: Completed = 0, Refunded = 1.
            migrationBuilder.Sql(@"
                UPDATE o
                SET o.PaidAt = sub.LastPaymentDate
                FROM Orders o
                CROSS APPLY (
                    SELECT
                        MAX(p.PaymentDate) AS LastPaymentDate,
                        COALESCE(SUM(p.Amount), 0) AS TotalPaid
                    FROM Payments p
                    WHERE p.OrderID = o.OrderID
                      AND p.PaymentStatus IN (0, 1)
                ) AS sub
                WHERE o.TotalAmount > 0
                  AND sub.LastPaymentDate IS NOT NULL
                  AND sub.TotalPaid >= o.TotalAmount
            ");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_ShiftID",
                table: "Refunds",
                column: "ShiftID");

            migrationBuilder.AddForeignKey(
                name: "FK_Refunds_CashierShifts_ShiftID",
                table: "Refunds",
                column: "ShiftID",
                principalTable: "CashierShifts",
                principalColumn: "ShiftID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Refunds_CashierShifts_ShiftID",
                table: "Refunds");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_ShiftID",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ShiftID",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ItemDiscountTotal",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "OrderDiscountTotal",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReservationFee",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Subtotal",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxAmount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxRate",
                table: "Orders");
        }
    }
}
