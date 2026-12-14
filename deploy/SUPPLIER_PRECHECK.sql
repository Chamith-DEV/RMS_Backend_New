/* ============================================================================
   Run BEFORE the AddSupplierDetails migration. READ ONLY: it only selects.

     sqlcmd -S <SERVER> -d RMS -E -b -I -i deploy\SUPPLIER_PRECHECK.sql

   Expected result: every query returns NO rows. Any row would make the migration
   stop (it rolls back and changes nothing), so fix that supplier first.
   ============================================================================ */
SET NOCOUNT ON;

PRINT N'1. Names used more than once (ignoring case and surrounding spaces)';
SELECT UPPER(LTRIM(RTRIM(s.Name))) AS DuplicateName, COUNT(*) AS Copies,
       MIN(s.SupplierID) AS FirstSupplierID, MAX(s.SupplierID) AS LastSupplierID
FROM dbo.Suppliers AS s
GROUP BY UPPER(LTRIM(RTRIM(s.Name)))
HAVING COUNT(*) > 1;

PRINT N'2. Names longer than 200 characters, or blank';
SELECT s.SupplierID, LEN(s.Name) AS NameLength, LEFT(s.Name, 60) AS NameStart
FROM dbo.Suppliers AS s
WHERE DATALENGTH(s.Name) > 400          -- nvarchar: 2 bytes per character, trailing spaces count
   OR LTRIM(RTRIM(s.Name)) = N'';

PRINT N'3. Other text too long for its new size (contact 100, phone 30, email 256)';
SELECT s.SupplierID,
       DATALENGTH(s.ContactPerson) / 2 AS ContactLength,
       DATALENGTH(s.Phone) / 2         AS PhoneLength,
       DATALENGTH(s.Email) / 2         AS EmailLength
FROM dbo.Suppliers AS s
WHERE DATALENGTH(s.ContactPerson) > 200
   OR DATALENGTH(s.Phone) > 60
   OR DATALENGTH(s.Email) > 512;
