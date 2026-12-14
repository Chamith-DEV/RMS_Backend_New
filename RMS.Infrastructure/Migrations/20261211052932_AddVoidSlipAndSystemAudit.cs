using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVoidSlipAndSystemAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PrintJobs_Type_KOTID",
                table: "PrintJobs");

            migrationBuilder.AddColumn<int>(
                name: "OrderItemID",
                table: "PrintJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "StaffID",
                table: "AuditLogs",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_OrderItemID_KOTID",
                table: "PrintJobs",
                columns: new[] { "OrderItemID", "KOTID" },
                unique: true,
                filter: "[OrderItemID] IS NOT NULL AND [IsReprint] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_Type_KOTID",
                table: "PrintJobs",
                columns: new[] { "Type", "KOTID" },
                unique: true,
                filter: "[KOTID] IS NOT NULL AND [IsReprint] = 0 AND [OrderItemID] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_PrintJobs_OrderItems_OrderItemID",
                table: "PrintJobs",
                column: "OrderItemID",
                principalTable: "OrderItems",
                principalColumn: "OrderItemID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PrintJobs_OrderItems_OrderItemID",
                table: "PrintJobs");

            migrationBuilder.DropIndex(
                name: "IX_PrintJobs_OrderItemID_KOTID",
                table: "PrintJobs");

            migrationBuilder.DropIndex(
                name: "IX_PrintJobs_Type_KOTID",
                table: "PrintJobs");

            migrationBuilder.DropColumn(
                name: "OrderItemID",
                table: "PrintJobs");

            migrationBuilder.AlterColumn<int>(
                name: "StaffID",
                table: "AuditLogs",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrintJobs_Type_KOTID",
                table: "PrintJobs",
                columns: new[] { "Type", "KOTID" },
                unique: true,
                filter: "[KOTID] IS NOT NULL AND [IsReprint] = 0");
        }
    }
}
