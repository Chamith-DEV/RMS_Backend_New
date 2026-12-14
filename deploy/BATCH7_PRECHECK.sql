/* ============================================================================
   Run BEFORE the AddVoidSlipAndSystemAudit migration. READ ONLY: it only selects.

     sqlcmd -S <SERVER> -d RMS -E -b -I -i deploy\BATCH7_PRECHECK.sql

   Expected: query 1 shows 20261210093313_AddWorkSessions as the newest applied
   migration, query 2 shows ONE row, queries 3 and 4 return NO rows.

   If query 1 shows an older migration, do not run deploy\BATCH7_MIGRATION.sql
   (it holds only this migration). Use "dotnet ef database update", which applies
   everything pending in order, and run the other prechecks in deploy\ first.
   ============================================================================ */
SET NOCOUNT ON;

PRINT N'1. Newest applied migrations';
SELECT TOP (3) MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId DESC;

PRINT N'2. The index that is dropped and recreated (expect one row)';
SELECT i.name, i.is_unique, i.filter_definition
FROM sys.indexes AS i
WHERE i.object_id = OBJECT_ID(N'dbo.PrintJobs') AND i.name = N'IX_PrintJobs_Type_KOTID';

PRINT N'3. Rows that would break the recreated unique index (expect none)';
SELECT p.[Type], p.KOTID, COUNT(*) AS Copies
FROM dbo.PrintJobs AS p
WHERE p.KOTID IS NOT NULL AND p.IsReprint = 0
GROUP BY p.[Type], p.KOTID
HAVING COUNT(*) > 1;

PRINT N'4. Default constraints on AuditLogs.StaffID (expect none)';
SELECT d.name
FROM sys.default_constraints AS d
JOIN sys.columns AS c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
WHERE d.parent_object_id = OBJECT_ID(N'dbo.AuditLogs') AND c.name = N'StaffID';
