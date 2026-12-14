-- ============================================================================
-- TAX_SNAPSHOT_BACKFILL.sql  --  OPTIONAL. NOT RUN. NOT COMMITTED.
--
-- READ-ONLY UNTIL YOU DECIDE: as written, this script only PREVIEWS and then ROLLS BACK.
-- It changes nothing until you deliberately replace the final ROLLBACK with COMMIT.
-- Do not run it on a schedule or as part of a deploy.
--
-- What it does: gives every OPEN order that has no tax snapshot yet (Orders.TaxName IS NULL,
-- i.e. created before the AddOrderTaxName migration) a snapshot of the tax rate that is
-- ACTIVE RIGHT NOW. After that, a later rate change no longer affects those bills.
--
-- When to use it: only if the active rate right now is the rate those open bills were
-- shown with. Do NOT use it if the rate was changed recently, or if partially paid bills
-- were paid under a different rate: the snapshot would lock in the wrong rate.
-- Check GET /api/tax/impact (openOrdersWithoutSnapshot) first; orders paid later get their
-- snapshot at payment anyway, so doing nothing is also safe.
--
-- Open = not paid (PaidAt IS NULL) and not cancelled (CancelledAt IS NULL).
-- Paid and cancelled orders are never touched.
-- ============================================================================

DECLARE @Name nvarchar(100), @Rate decimal(5,2);

SELECT @Name = LEFT(Name, 100), @Rate = Rate FROM TaxSettings WHERE IsActive = 1;

-- No active setting means the system currently bills 0% under the name "No Tax".
IF @Name IS NULL
BEGIN
    SET @Name = N'No Tax';
    SET @Rate = 0;
END

-- PREVIEW: the rate that would be written and how many orders it would touch.
SELECT @Name AS TaxNameToWrite, @Rate AS TaxRateToWrite,
       (SELECT COUNT(*) FROM Orders WHERE PaidAt IS NULL AND CancelledAt IS NULL AND TaxName IS NULL) AS OpenOrdersWithoutSnapshot;

BEGIN TRANSACTION;

UPDATE Orders
SET TaxName = @Name,
    TaxRate = @Rate
WHERE PaidAt IS NULL
  AND CancelledAt IS NULL
  AND TaxName IS NULL;

SELECT @@ROWCOUNT AS RowsUpdatedInThisTransaction;

-- Safe default: undo everything. To apply for real, change this line to COMMIT TRANSACTION;
ROLLBACK TRANSACTION;
