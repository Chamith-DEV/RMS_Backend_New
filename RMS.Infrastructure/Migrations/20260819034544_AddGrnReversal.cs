using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGrnReversal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GrnReversals",
                columns: table => new
                {
                    ReversalID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GRNID = table.Column<int>(type: "int", nullable: false),
                    ReversedByStaffID = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReversedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrnReversals", x => x.ReversalID);
                    table.ForeignKey(
                        name: "FK_GrnReversals_GRNs_GRNID",
                        column: x => x.GRNID,
                        principalTable: "GRNs",
                        principalColumn: "GRNID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrnReversals_Staff_ReversedByStaffID",
                        column: x => x.ReversedByStaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GrnReversalItems",
                columns: table => new
                {
                    GrnReversalItemID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReversalID = table.Column<int>(type: "int", nullable: false),
                    ItemID = table.Column<int>(type: "int", nullable: false),
                    QuantityReversed = table.Column<decimal>(type: "decimal(10,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrnReversalItems", x => x.GrnReversalItemID);
                    table.ForeignKey(
                        name: "FK_GrnReversalItems_GrnReversals_ReversalID",
                        column: x => x.ReversalID,
                        principalTable: "GrnReversals",
                        principalColumn: "ReversalID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GrnReversalItems_InventoryItems_ItemID",
                        column: x => x.ItemID,
                        principalTable: "InventoryItems",
                        principalColumn: "ItemID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GrnReversalItems_ItemID",
                table: "GrnReversalItems",
                column: "ItemID");

            migrationBuilder.CreateIndex(
                name: "IX_GrnReversalItems_ReversalID",
                table: "GrnReversalItems",
                column: "ReversalID");

            migrationBuilder.CreateIndex(
                name: "IX_GrnReversals_GRNID",
                table: "GrnReversals",
                column: "GRNID");

            migrationBuilder.CreateIndex(
                name: "IX_GrnReversals_ReversedByStaffID",
                table: "GrnReversals",
                column: "ReversedByStaffID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GrnReversalItems");

            migrationBuilder.DropTable(
                name: "GrnReversals");
        }
    }
}
