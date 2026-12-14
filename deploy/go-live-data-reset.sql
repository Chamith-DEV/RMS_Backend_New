/* ============================================================================
   !!!  DESTRUCTIVE.  REVIEW ONLY.  go-live-data-reset.sql  !!!
   NOT RUN.  NOT COMMITTED.

   **THIS SCRIPT DELETES TEST ORDERS, PAYMENTS, REFUNDS, SHIFTS, EXPENSES, TICKETS, RESERVATIONS
     AND LOG ROWS.  RUN IT ONLY ON A DATABASE THAT HAS A *VERIFIED, RESTORABLE BACKUP* TAKEN
     MOMENTS BEFORE.  STOP THE API FIRST.**

   As written it only PREVIEWS: it ends with ROLLBACK, so nothing changes until you deliberately
   replace that last ROLLBACK with COMMIT.  Three guards stop it before it deletes anything:
     1. @ExpectedDatabase must equal DB_NAME()   (stops it running on the wrong database)
     2. @ConfirmBackupTaken must be set to 1     (you confirm a verified backup exists)
     3. The server and database name are printed first so you can read them.

   KEEPS (configuration): MenuCategories, MenuItems, Modifiers, MenuItemModifiers, RestaurantTables
     (only their Status is set back to Available), TaxSettings, Discounts, DiscountMenuItems,
     RestaurantSettings, Roles, Permissions, RolePermissions, Staff, ExpenseCategories, Suppliers,
     InventoryItems (see the stock note below), InvoiceCounters (see below).

   DELETES (test data): AuditLogs, LoginLogs, OrderItemDiscounts, OrderDiscounts, OrderItemModifiers,
     PrintJobs, KitchenTicketItems, KitchenTickets, Refunds, Payments, CashMovements, OrderItems, DineInOrders,
     TakeawayOrders, Orders, Expenses, CashierShifts, Reservations, DailyOrderCounters,
     DailyKOTCounters; optionally Customers and stock movements created since a date you give.

   AuditLogs: deleted on purpose.  The customer's audit trail should start at go-live, so the rows
     written during testing (staff changes, voids, refunds, shifts, settings ...) are removed too.
     This is plain SQL run by an administrator account: the EF "append-only" guard in the API and the
     DENY UPDATE, DELETE given to the application login (INSTALL_BACKEND.md 4.1) do not apply to it.
     Run it as the migration/admin account, NOT as the application login (that DELETE would be refused).
     The reset itself is not written to the audit log.  The table definition (new columns, indexes) needs
     no handling here: it deletes whole rows only.

   COUNTERS
     * DailyOrderCounters / DailyKOTCounters: keyed by business date, restart at 1 each day anyway.
       With all test orders and tickets deleted, clearing them is safe: no number can repeat.
     * InvoiceCounters: LEFT ALONE.  Test invoices already consumed numbers; leaving the counter means
       the first real invoice continues after them (a gap, but never a duplicate).  Resetting is only
       safe if NO test invoice ever left the building (printed, shown to a customer, or exported).  The
       opt-in block is at the bottom, commented out.
     * IDENTITY columns (OrderID, PaymentID ...) are NOT reseeded: IDs simply continue.  Harmless.

   STOCK: InventoryItems.StockQuantity is a running balance.  Deleting test stock movements does NOT
     undo their effect on the balance, and the correct balance cannot be derived from the data.  After
     this script, do a physical stock count and enter it (the commented template below, or the app's
     stock adjustment screen).  Test sales may also have reduced stock.

   CUSTOMERS: only customers created on/after @CustomerCreatedSince are deleted (NULL = delete none).
     Real customers entered before go-live are never touched when you set the date correctly.
   ============================================================================ */

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- ===== EDIT THESE THREE (and nothing else) =====================================================
DECLARE @ExpectedDatabase      sysname   = N'';     -- REQUIRED: type the database name. Must equal DB_NAME().
DECLARE @ConfirmBackupTaken    bit       = 0;       -- REQUIRED: set to 1 only after a verified backup exists.
DECLARE @CustomerCreatedSince  datetime2 = NULL;    -- e.g. '2026-11-01T00:00:00'. NULL = keep all customers.
DECLARE @StockMovementsSince   datetime2 = NULL;    -- e.g. '2026-11-01T00:00:00'. NULL = keep all GRNs, issues, adjustments.
-- ================================================================================================

PRINT N'Server  : ' + @@SERVERNAME;
PRINT N'Database: ' + DB_NAME();
PRINT N'Time    : ' + CONVERT(nvarchar(30), SYSDATETIME(), 121);

IF @ExpectedDatabase IS NULL OR @ExpectedDatabase = N'' OR @ExpectedDatabase <> DB_NAME()
    THROW 50001, N'ABORTED: @ExpectedDatabase is empty or does not equal the current database. Nothing was changed.', 1;
IF @ConfirmBackupTaken <> 1
    THROW 50002, N'ABORTED: @ConfirmBackupTaken is not 1. Take and verify a backup first. Nothing was changed.', 1;

-- ---- row counts ------------------------------------------------------------------------------
CREATE TABLE #Counts (TableName sysname NOT NULL PRIMARY KEY, RowsBefore bigint NULL, RowsAfter bigint NULL);
INSERT INTO #Counts (TableName) VALUES
 (N'AuditLogs'),(N'LoginLogs'),(N'OrderItemDiscounts'),(N'OrderDiscounts'),(N'OrderItemModifiers'),
 (N'PrintJobs'),(N'KitchenTicketItems'),(N'KitchenTickets'),(N'Refunds'),(N'Payments'),(N'CashMovements'),(N'OrderItems'),
 (N'DineInOrders'),(N'TakeawayOrders'),(N'Orders'),(N'Expenses'),(N'CashierShifts'),(N'Reservations'),
 (N'Customers'),(N'StockIssueItems'),(N'StockIssues'),(N'StockAdjustments'),(N'GrnReversalItems'),
 (N'GrnReversals'),(N'GRNItems'),(N'GRNs'),(N'DailyOrderCounters'),(N'DailyKOTCounters'),(N'InvoiceCounters'),
 -- kept tables, shown so you can see they are unchanged:
 (N'MenuItems'),(N'MenuCategories'),(N'Modifiers'),(N'RestaurantTables'),(N'TaxSettings'),(N'Discounts'),
 (N'RestaurantSettings'),(N'Staff'),(N'ExpenseCategories'),(N'Suppliers'),(N'InventoryItems');

DECLARE @t sysname, @sql nvarchar(400);
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM #Counts;
OPEN c; FETCH NEXT FROM c INTO @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'UPDATE #Counts SET RowsBefore = (SELECT COUNT_BIG(*) FROM dbo.' + QUOTENAME(@t) + N') WHERE TableName = N''' + @t + N''';';
    EXEC (@sql);
    FETCH NEXT FROM c INTO @t;
END
CLOSE c; DEALLOCATE c;

BEGIN TRANSACTION;

-- ---- children first ---------------------------------------------------------------------------
DELETE FROM dbo.AuditLogs;                 -- references Orders / Staff
DELETE FROM dbo.LoginLogs;
DELETE FROM dbo.OrderItemDiscounts;
DELETE FROM dbo.OrderDiscounts;
DELETE FROM dbo.OrderItemModifiers;
DELETE FROM dbo.PrintJobs;                 -- references KitchenTickets / Payments
DELETE FROM dbo.KitchenTicketItems;
DELETE FROM dbo.KitchenTickets;
DELETE FROM dbo.Refunds;                   -- references Payments and CashierShifts
DELETE FROM dbo.Payments;                  -- references Orders and CashierShifts
DELETE FROM dbo.CashMovements;             -- references CashierShifts
DELETE FROM dbo.OrderItems;
DELETE FROM dbo.DineInOrders;              -- subtype tables of Orders (TPT mapping)
DELETE FROM dbo.TakeawayOrders;
DELETE FROM dbo.Orders;                    -- references Reservations, Customers, RestaurantTables
DELETE FROM dbo.Expenses;                  -- expenses are NOT linked to shifts
DELETE FROM dbo.CashierShifts;
DELETE FROM dbo.Reservations;              -- references Customers, RestaurantTables

-- Customers created during testing (optional, by date). Nothing that remains references them.
IF @CustomerCreatedSince IS NOT NULL
    DELETE FROM dbo.Customers WHERE CreatedAt >= @CustomerCreatedSince;

-- Stock movements created during testing (optional, by date). Balances are NOT recalculated (see header).
IF @StockMovementsSince IS NOT NULL
BEGIN
    DELETE si FROM dbo.StockIssueItems si JOIN dbo.StockIssues s ON s.StockIssueID = si.StockIssueID WHERE s.IssuedDate >= @StockMovementsSince;
    DELETE FROM dbo.StockIssues      WHERE IssuedDate >= @StockMovementsSince;
    DELETE FROM dbo.StockAdjustments WHERE AdjustmentDate >= @StockMovementsSince;

    DELETE ri FROM dbo.GrnReversalItems ri JOIN dbo.GrnReversals r ON r.ReversalID = ri.ReversalID JOIN dbo.GRNs g ON g.GRNID = r.GRNID WHERE g.ReceivedDate >= @StockMovementsSince;
    DELETE r  FROM dbo.GrnReversals r JOIN dbo.GRNs g ON g.GRNID = r.GRNID WHERE g.ReceivedDate >= @StockMovementsSince;
    DELETE gi FROM dbo.GRNItems gi JOIN dbo.GRNs g ON g.GRNID = gi.GRNID WHERE g.ReceivedDate >= @StockMovementsSince;
    DELETE FROM dbo.GRNs WHERE ReceivedDate >= @StockMovementsSince;
END

-- Tables left "Occupied"/"Reserved"/"Cleaning" by test orders go back to Available (enum value 0).
UPDATE dbo.RestaurantTables SET Status = 0 WHERE Status <> 0;

-- Order and KOT numbers restart at 1 (safe: all orders and tickets are gone).
DELETE FROM dbo.DailyOrderCounters;
DELETE FROM dbo.DailyKOTCounters;

/* ---- OPT-IN, ONLY IF NO TEST INVOICE EVER LEFT THE BUILDING --------------------------------------
   Resets the invoice number sequence.  If a test receipt was printed, shown to a customer or exported,
   a later real invoice with the same number would be a duplicate.  Leave this commented out unless
   you are certain.  (Orders.InvoiceNumber is unique, but all orders are deleted above.)

UPDATE dbo.InvoiceCounters SET LastNumber = 0;
--------------------------------------------------------------------------------------------------- */

/* ---- STOCK: enter the physical count AFTER the reset (template, commented out) --------------------
UPDATE dbo.InventoryItems SET StockQuantity = 0 WHERE ItemCode = N'...';   -- one line per counted item
--------------------------------------------------------------------------------------------------- */

-- ---- counts after (inside the transaction) -----------------------------------------------------
DECLARE c2 CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM #Counts;
OPEN c2; FETCH NEXT FROM c2 INTO @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'UPDATE #Counts SET RowsAfter = (SELECT COUNT_BIG(*) FROM dbo.' + QUOTENAME(@t) + N') WHERE TableName = N''' + @t + N''';';
    EXEC (@sql);
    FETCH NEXT FROM c2 INTO @t;
END
CLOSE c2; DEALLOCATE c2;

SELECT TableName, RowsBefore, RowsAfter, RowsBefore - RowsAfter AS RowsRemoved
FROM #Counts ORDER BY CASE WHEN RowsBefore <> RowsAfter THEN 0 ELSE 1 END, TableName;

SELECT ItemCode, Name, StockQuantity AS StockQuantityNow_NotRecalculated FROM dbo.InventoryItems ORDER BY Name;

-- ===== SAFE DEFAULT: undo everything. To apply for real, replace the next line with COMMIT TRANSACTION; =====
ROLLBACK TRANSACTION;
PRINT N'ROLLED BACK. Nothing was changed.';

DROP TABLE #Counts;
