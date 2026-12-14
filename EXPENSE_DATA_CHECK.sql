-- ============================================================================
-- EXPENSE_DATA_CHECK.sql  --  READ-ONLY. Contains only SELECT statements.
-- Run in SSMS against the RMS database and paste the result back.
-- Not part of any project, not committed.
--
-- Purpose: find existing rows that the new create/update validation would reject
-- on their next edit (reads are unaffected). Every count should be 0.
-- ============================================================================

SELECT 'Expenses.Description > 500'  AS [check], COUNT(*) AS [rows] FROM Expenses WHERE LEN(Description) > 500
UNION ALL
SELECT 'Expenses.Reference > 100',     COUNT(*) FROM Expenses WHERE LEN(Reference) > 100
UNION ALL
SELECT 'Expenses.VoidReason > 500',    COUNT(*) FROM Expenses WHERE LEN(VoidReason) > 500
UNION ALL
SELECT 'ExpenseCategories.Name > 100', COUNT(*) FROM ExpenseCategories WHERE LEN(Name) > 100
UNION ALL
SELECT 'ExpenseCategories.Description > 250', COUNT(*) FROM ExpenseCategories WHERE LEN(Description) > 250
UNION ALL
-- Payment methods outside the new list (case-insensitive; "BankTransfer" is also accepted).
SELECT 'Expenses.PaymentMethod not in list', COUNT(*) FROM Expenses
WHERE LTRIM(RTRIM(PaymentMethod)) NOT IN ('Cash', 'Card', 'Bank Transfer', 'BankTransfer', 'Other')
UNION ALL
-- Amounts with more than 2 decimals cannot exist in decimal(10,2); listed for completeness.
SELECT 'Expenses.Amount <= 0', COUNT(*) FROM Expenses WHERE Amount <= 0
UNION ALL
-- Case-insensitive duplicate category names (the rename check would collide on these).
SELECT 'ExpenseCategories duplicate names (case-insensitive)', COUNT(*) FROM (
    SELECT LOWER(LTRIM(RTRIM(Name))) AS n FROM ExpenseCategories
    GROUP BY LOWER(LTRIM(RTRIM(Name))) HAVING COUNT(*) > 1) d;

-- Detail: distinct payment methods currently stored, with counts.
SELECT PaymentMethod, COUNT(*) AS [rows] FROM Expenses GROUP BY PaymentMethod ORDER BY [rows] DESC;
