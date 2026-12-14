using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RMS.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixInvoiceCounterIdentity : Migration
    {
        // SQL Server cannot remove IDENTITY from an existing column (EF throws when it tries
        // to script AlterColumn). The table is rebuilt instead, copying any existing rows so
        // no invoice counter value is lost.

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                CREATE TABLE [dbo].[InvoiceCounters_New] (
                    [Year] int NOT NULL,
                    [LastNumber] int NOT NULL,
                    CONSTRAINT [PK_InvoiceCounters_New] PRIMARY KEY ([Year])
                )");

            migrationBuilder.Sql(@"
                INSERT INTO [dbo].[InvoiceCounters_New] ([Year], [LastNumber])
                SELECT [Year], [LastNumber] FROM [dbo].[InvoiceCounters]");

            migrationBuilder.Sql("DROP TABLE [dbo].[InvoiceCounters]");

            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[InvoiceCounters_New]', N'InvoiceCounters'");
            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[PK_InvoiceCounters_New]', N'PK_InvoiceCounters', N'OBJECT'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                CREATE TABLE [dbo].[InvoiceCounters_Old] (
                    [Year] int NOT NULL IDENTITY(1,1),
                    [LastNumber] int NOT NULL,
                    CONSTRAINT [PK_InvoiceCounters_Old] PRIMARY KEY ([Year])
                )");

            migrationBuilder.Sql(@"
                SET IDENTITY_INSERT [dbo].[InvoiceCounters_Old] ON;
                INSERT INTO [dbo].[InvoiceCounters_Old] ([Year], [LastNumber])
                SELECT [Year], [LastNumber] FROM [dbo].[InvoiceCounters];
                SET IDENTITY_INSERT [dbo].[InvoiceCounters_Old] OFF;");

            migrationBuilder.Sql("DROP TABLE [dbo].[InvoiceCounters]");

            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[InvoiceCounters_Old]', N'InvoiceCounters'");
            migrationBuilder.Sql(
                "EXEC sp_rename N'[dbo].[PK_InvoiceCounters_Old]', N'PK_InvoiceCounters', N'OBJECT'");
        }
    }
}
