using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationFeeSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // If the unique index cannot be built, a script run must roll back, not carry on.
            migrationBuilder.Sql("SET XACT_ABORT ON;");

            migrationBuilder.AddColumn<decimal>(
                name: "ReservationFee",
                table: "RestaurantSettings",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.UpdateData(
                table: "RestaurantSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "ReservationFee",
                value: 0m);

            migrationBuilder.CreateIndex(
                name: "UX_Orders_ReservationID_Live",
                table: "Orders",
                column: "ReservationID",
                unique: true,
                filter: "[ReservationID] IS NOT NULL AND [CancelledAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Orders_ReservationID_Live",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReservationFee",
                table: "RestaurantSettings");
        }
    }
}
