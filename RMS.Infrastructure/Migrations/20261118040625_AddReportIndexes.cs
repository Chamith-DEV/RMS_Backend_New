using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Refunds_RefundDate",
                table: "Refunds",
                column: "RefundDate")
                .Annotation("SqlServer:Include", new[] { "PaymentID", "Amount" });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_PaymentDate",
                table: "Payments",
                column: "PaymentDate")
                .Annotation("SqlServer:Include", new[] { "PaymentStatus", "OrderID", "Amount", "TaxAmount", "DiscountAmount", "ReservationFee", "PaymentMethod" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaidAt",
                table: "Orders",
                column: "PaidAt");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_VoidedAt",
                table: "OrderItems",
                column: "VoidedAt");

            migrationBuilder.CreateIndex(
                name: "IX_OrderDiscounts_AppliedAt",
                table: "OrderDiscounts",
                column: "AppliedAt")
                .Annotation("SqlServer:Include", new[] { "DiscountID", "AmountApplied" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Refunds_RefundDate",
                table: "Refunds");

            migrationBuilder.DropIndex(
                name: "IX_Payments_PaymentDate",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaidAt",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_VoidedAt",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_OrderDiscounts_AppliedAt",
                table: "OrderDiscounts");
        }
    }
}
