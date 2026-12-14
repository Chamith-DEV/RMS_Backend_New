using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscountValidityDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "StartDate",
                table: "Discounts",
                newName: "ValidTo");

            migrationBuilder.RenameColumn(
                name: "EndDate",
                table: "Discounts",
                newName: "ValidFrom");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ValidTo",
                table: "Discounts",
                newName: "StartDate");

            migrationBuilder.RenameColumn(
                name: "ValidFrom",
                table: "Discounts",
                newName: "EndDate");
        }
    }
}
