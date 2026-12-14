using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Any error rolls the whole migration back, also when the script is run with sqlcmd or SSMS
            // (a failed resize or unique index would otherwise be skipped and the rest committed).
            migrationBuilder.Sql("SET XACT_ABORT ON;");

            // Plain ALTER COLUMN instead of AlterColumn: these columns have no default constraint, so
            // EF's "drop the constraint first" block is not needed. SQL Server stops with an error (and
            // the migration rolls back) if existing text is longer than the new size.
            migrationBuilder.Sql("ALTER TABLE [Suppliers] ALTER COLUMN [Name] nvarchar(200) NOT NULL;");
            migrationBuilder.Sql("ALTER TABLE [Suppliers] ALTER COLUMN [ContactPerson] nvarchar(100) NULL;");
            migrationBuilder.Sql("ALTER TABLE [Suppliers] ALTER COLUMN [Phone] nvarchar(30) NULL;");
            migrationBuilder.Sql("ALTER TABLE [Suppliers] ALTER COLUMN [Email] nvarchar(256) NULL;");

            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Suppliers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Suppliers",
                type: "bit",
                nullable: false,
                defaultValue: true);   // every existing supplier stays active

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Suppliers",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierName",
                table: "GRNs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            // Every existing receipt keeps the supplier name it has today. EXEC, because the column is
            // added earlier in the same script batch.
            migrationBuilder.Sql(
                "EXEC(N'UPDATE g SET g.[SupplierName] = s.[Name] FROM [GRNs] AS g " +
                "INNER JOIN [Suppliers] AS s ON s.[SupplierID] = g.[SupplierID] WHERE g.[SupplierName] IS NULL;');");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_Name",
                table: "Suppliers",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Suppliers_Name",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "SupplierName",
                table: "GRNs");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ContactPerson",
                table: "Suppliers",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldNullable: true);
        }
    }
}
