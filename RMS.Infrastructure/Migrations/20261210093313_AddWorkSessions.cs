using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hand-added: any failing statement rolls the whole migration back.
            migrationBuilder.Sql("SET XACT_ABORT ON;");

            migrationBuilder.CreateTable(
                name: "WorkSessions",
                columns: table => new
                {
                    WorkSessionID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StaffID = table.Column<int>(type: "int", nullable: false),
                    ClockInAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClockOutAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedByStaffID = table.Column<int>(type: "int", nullable: true),
                    AdminChangedByStaffID = table.Column<int>(type: "int", nullable: true),
                    AdminChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkSessions", x => x.WorkSessionID);
                    table.CheckConstraint("CK_WorkSessions_ClockOut", "[ClockOutAt] IS NULL OR [ClockOutAt] >= [ClockInAt]");
                    table.ForeignKey(
                        name: "FK_WorkSessions_Staff_AdminChangedByStaffID",
                        column: x => x.AdminChangedByStaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkSessions_Staff_ClosedByStaffID",
                        column: x => x.ClosedByStaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkSessions_Staff_StaffID",
                        column: x => x.StaffID,
                        principalTable: "Staff",
                        principalColumn: "StaffID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkSessions_AdminChangedByStaffID",
                table: "WorkSessions",
                column: "AdminChangedByStaffID");

            migrationBuilder.CreateIndex(
                name: "IX_WorkSessions_ClockInAt",
                table: "WorkSessions",
                column: "ClockInAt");

            migrationBuilder.CreateIndex(
                name: "IX_WorkSessions_ClosedByStaffID",
                table: "WorkSessions",
                column: "ClosedByStaffID");

            migrationBuilder.CreateIndex(
                name: "IX_WorkSessions_StaffID_ClockInAt",
                table: "WorkSessions",
                columns: new[] { "StaffID", "ClockInAt" });

            migrationBuilder.CreateIndex(
                name: "UX_WorkSessions_StaffID_Open",
                table: "WorkSessions",
                column: "StaffID",
                unique: true,
                filter: "[ClockOutAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkSessions");
        }
    }
}
