# RMS code review: bugs and errors

Reviewed 2026-09-30 on branch `fix/review-bugs` (with the uncommitted working-tree changes).

**Method:** read-only review. I did not run the app, call endpoints or execute SQL. I read the services, controllers, hubs, `Program.cs` and most of `RMSDbContext`. I only skimmed `ReportService`, `MenuService` and the PDF documents (`ReceiptDocument`, `KitchenTicketDocument`). `StockAlertHub`, `TaxController`, `ExpensesController`, `DiscountsController`, `MenuItemsController`, `ModifiersController` and `CategoriesController` were not read.

**Tags:** `REPEAT` = already in my previous review (the chat summary given just before this file was requested). `NEW` = found in this pass.

## Correction to the previous review

The previous review said it "saw no `rowversion` concurrency tokens". That was **wrong**. `Order`, `InventoryItem` and `RestaurantTable` all have `RowVersion` (`IsRowVersion()` in `RMSDbContext`). Two effects:
- Some races I described as silent lost updates are actually rejected by EF. The consequence is an **unhandled `DbUpdateConcurrencyException`, which returns HTTP 500** (see N5). Findings 2 and 13 are annotated accordingly.
- `DbUpdateConcurrencyException` is not caught anywhere in the solution.

---

## A. Verify before merging

| # | Sev | Tag | Finding |
|---|-----|-----|---------|
| 1 | High | REPEAT | **The raw SQL I added has never been executed.** The counter services use `Database.SqlQuery<int>(...).ToListAsync()` on `UPDATE ... OUTPUT INSERTED.LastNumber`, and the row locks use `SqlQuery<int>` on `SELECT ... WITH (UPDLOCK, ROWLOCK)`. If EF wraps a scalar `SqlQuery` in `SELECT ... FROM (<sql>) AS s`, SQL Server rejects the `UPDATE ... OUTPUT` inside a subquery, and every order, KOT and invoice number would fail. The daily counters also pass a `DateOnly` as a raw SQL parameter (untested). Test order creation, send-to-kitchen and payment once. Fallback: an ADO.NET command on `GetDbConnection()` using the current transaction. Files: `AtomicCounter.cs`, `InvoiceNumberService.cs`, `DailyOrderNumberService.cs`, `DailyKOTNumberService.cs`, `PaymentService.LockOrderAsync`, `InventoryService.LockItemsAsync`. |

## B. Concurrency and data integrity

| # | Sev | Tag | Finding |
|---|-----|-----|---------|
| 2 | High | REPEAT | `OrderService.AddItemsAsync`, `VoidItemAsync` and the discount methods in `PaymentService` do not take the order lock the payment path takes. `AddItemsAsync` checks `PaidAt`, has no transaction, and saves the items before `RecalculateTotalAsync` and `RecalculateDiscountsAsync` (separate saves). *Annotation:* because `Order` has a `RowVersion`, a payment committing in between makes `RecalculateTotalAsync` throw `DbUpdateConcurrencyException` (see N5). The new items are already saved, so you get a 500 and items on the order with a stale total. |
| 3 | High | REPEAT | `SendToKitchenAsync` has no transaction and no lock. It makes two saves, so a failure in between leaves empty tickets and burned KOT numbers. Two quick taps both see the same "unsent" items and create duplicate tickets. (The unique index on `KitchenTicketItem` only stops duplicate links, not duplicate tickets.) |
| 4 | High | REPEAT | **Dine-in table can get stuck.** Table rule 1 (added previously) blocks freeing a table with an unpaid dine-in order, and the API has no way to cancel or close an unpaid order, so a mistakenly created order pins its table for good. `DeleteTableAsync` can't remove it either. Needs an order-cancel path or an Admin override. |
| 5 | High | REPEAT | `ShiftService.CloseShiftAsync` totals cash from a snapshot loaded at the start. A payment or cash movement landing during the close is attached to the shift but missing from `ExpectedCash`. |
| 6 | High | REPEAT | `OpenShiftAsync` is check-then-insert, so two requests can create two open shifts for one cashier. I found no unique or filtered index for "one open shift per staff" in the model configuration I read. `PaymentService.GetOpenShiftAsync` would then pick an arbitrary one. |
| 10 | Med | REPEAT | Reservations: `HasConflictAsync` is check-then-insert (double booking). `CheckInAsync` sets the table to Occupied without checking its state. `UpdateReservationAsync` doesn't check the new `TableID` exists (FK error, 500). `CreateReservationAsync` saves the new customer before the reservation (orphan customer on failure) and skips the phone-uniqueness check. Past dates are accepted. |
| 13 | Med | REPEAT | Inventory: `CreateAdjustmentAsync` and stock issues don't check `IsActive`. `GetLowStockItemsAsync` appears to include inactive items. `CreateItemAsync` doesn't validate `ReorderLevel >= 0`. *Annotation:* concurrent adjustments to one item are stopped by the `RowVersion` (500, see N5), not silently overwritten. |
| 14 | Med | REPEAT | `MenuService`: deleting a category or menu item that is referenced elsewhere throws an FK exception (500). `CreateMenuItemAsync` doesn't check that `CategoryID` exists. Price and modifier `ExtraPrice` aren't range-checked. |
| 15 | Med | REPEAT | Partial-payment `dto.Amount` isn't rounded to 2 dp. The column is `decimal(10,2)`, so the stored value can differ from the value used for the `closesOrder` comparison. |
| 16 | Med | REPEAT | SignalR broadcasts after a payment or kitchen send can throw after the data has committed. The cashier sees a 500, retries, and gets "already paid". |
| 12 | Med | REPEAT | `ExpenseService.UpdateExpenseAsync` doesn't check `IsVoided`, so voided expenses can be edited. |
| 17 | Med | REPEAT | `BankCard` discounts are never checked against the payment method or card (`CheckEligibility` has no bank rule). |
| N13 | Med | NEW | **Orders can be linked to any reservation and billed its fee.** `CreateDineInOrderAsync` stores `ReservationID = dto.ReservationID` even when the reservation isn't CheckedIn for that table, or doesn't exist (FK error, 500). `BillingCalculator` then adds `ReservationFee` to that order's `GrandTotal`. Two orders linked to the same reservation are each charged the fee. Only the `linkedCheckedIn` case is guarded. |
| N4 | Med | NEW | **`Customer.Phone` has no unique index.** Uniqueness is enforced only in `CustomerService` (check-then-insert). `ReservationService.CreateCustomerAsync` and the "new customer" path in `CreateReservationAsync` skip the check entirely, so duplicate phone numbers are easy to create. |
| N6 | Med | NEW | **"Only one active tax rate" is not enforced.** The `RMSDbContext` comment says so, but there is no filtered unique index on `TaxSetting.IsActive`. Two concurrent `SetTaxRateAsync` calls can leave two active rows, and billing uses `FirstOrDefault(IsActive)`, which is arbitrary. |
| N5 | Med | NEW | **`DbUpdateConcurrencyException` is never handled.** Conflicts on `Order`, `InventoryItem` and `RestaurantTable` return a raw 500 with no retry or message. This affects add-items/void/discount vs payment, stock adjustments, table status changes (including the new `CheckManualStatusChangeAsync`), reservation check-in and table claiming. |
| N1 | Med | NEW | **Shifts can be stuck open.** `CloseShiftAsync` requires `shift.StaffID == staffID`, even for Admin. If the cashier is deactivated (login blocked) or never returns, nobody can close the shift, and `OpenShiftAsync` blocks that cashier from opening another. |
| N2 | Med | NEW | **Cash movements on someone else's shift.** `RecordCashMovementAsync` checks only that the shift is open, not that it belongs to the caller. Any Admin or Cashier can post cash in/out to another cashier's drawer, changing their `ExpectedCash`. |

## C. Authorization, security and configuration

| # | Sev | Tag | Finding |
|---|-----|-----|---------|
| 18 | Med | REPEAT | JWTs stay valid for their full life (default 480 min). Deactivating a staff member or changing a role has no effect until expiry, because `IsActive` is only checked at login. |
| 19 | Med | REPEAT | `KitchenHub.JoinStation` accepts any string from any authenticated user, so any role can join the Kitchen or Bar groups, or any group name. |
| 20 | Low | REPEAT | `OrderHub` broadcasts full order DTOs (including customer data) to all connected clients. |
| 21 | Low | REPEAT | Config: login rate limit is per IP only. CORS is hardcoded to `http://localhost:3000`. `int.Parse(Jwt:ExpiryMinutes)` throws on a bad value. The JWT key length isn't validated. |
| 22 | Med | REPEAT | There is no global exception handler, so `DbUpdateException` and non-payment SQL deadlocks (1205) surface as raw 500s. |
| 23 | Low | REPEAT | Error codes are mapped from message substrings in several controllers, which is fragile. Some endpoints return `ErrorDto` with a code and others return `{ message }` only. |
| N7 | Med | NEW | **Receipts readable by any role.** `ReceiptsController` is `[Authorize]` only, so Kitchen Staff and Storekeeper can read any payment's receipt (amounts, customer, staff). Kitchen ticket lists and PDFs are likewise open to every authenticated role. |
| N3 | Low | NEW | `ShiftsController.GetShift` and `GetHistory` (Admin/Cashier) have no ownership check, so any cashier can see every colleague's cash totals. |
| N14 | Low | NEW | **Login rate limit behind a proxy.** The limiter partitions on `RemoteIpAddress`, and `Program.cs` has no `UseForwardedHeaders`. Behind a reverse proxy every client shares one partition, so five logins per minute for the whole restaurant. |
| N12 | Low | NEW | `GetTicketPdf` takes `isReprint` from the query string. Anyone can print an original-looking ticket repeatedly, and reprints aren't logged. |

## D. Validation and API consistency

| # | Sev | Tag | Finding |
|---|-----|-----|---------|
| N11 | Low | NEW | `DiscountService`: `MinQuantity`, `MinOrderAmount` and `Name` aren't validated (negative values, empty name). A `Seasonal` discount can be saved without a date range and is then never eligible. Category-specific fields aren't enforced on create or update. |
| N10 | Low | NEW | `ExpenseService`: `PaymentMethod` is free text (unlike the `PaymentMethod` enum used for payments), future `ExpenseDate` isn't rejected, and edits don't record who made them. |
| N8 | Low | NEW | Not-found returns 400 instead of 404 in places: `CustomersController.Update` (service returns "Customer not found." as an error) and `ReceiptsController` ("Payment not found."). |
| N9 | Low | NEW | `BusinessClock`: an invalid `Restaurant:BusinessDayStartHour` silently falls back to 0. `FindSystemTimeZoneById` runs in the singleton's constructor, so a missing time zone fails on the first request, not at startup. |

## E. Performance and minor

| # | Sev | Tag | Finding |
|---|-----|-----|---------|
| 24 | Med | REPEAT | `KitchenController.GetTicketPdf` loads every ticket ever for both stations, with deep includes, to find one. `GetTickets` is unbounded (no date filter). |
| 25 | Med | REPEAT | `CustomerService.GetAllCustomersAsync` is N+1: it loads each customer's orders and payments. It also calls the synchronous `_db.RestaurantTables.Find` inside loops. |
| 26 | Low | REPEAT | `CustomerService.TotalSpent` counts only `Completed` payments and ignores `Refunded` ones, which doesn't match `BillingCalculator.SumPaidAsync`. There are two divergent copies of create-customer and get-by-phone logic (`ReservationService` and `CustomerService`). |
| 27 | Low | REPEAT | `KitchenTicketDocument` prints `DateTime.Now` (server-local), while the rest of the system uses UTC and the business clock. |
| 28 | Low | REPEAT | `CreateDineInOrderAsync` allocates the daily order number before claiming the table, so a failed claim burns a number. The comment there ("in its own transaction") is stale. |
| 29 | Low | REPEAT | `ReportService` filters payments by `PaymentDate` and orders by `PaidAt`, and counts `Refunded` payments as revenue (skimmed, please verify totals against refunds). |
| 30 | Low | REPEAT | Repo hygiene: the working tree has uncommitted changes including the new `AddStorekeeperRole` migration (review its `Up()` before applying). The last commit is labelled "WIP … do not push". |

---

## Counts

- **NEW:** 14 (N1–N14)
- **REPEAT:** 26 items carried over, with annotations on findings 2 and 13 and the correction above.

Not reviewed: `StockAlertHub`, `TaxController`, `ExpensesController`, `DiscountsController`, `MenuItemsController`, `ModifiersController` and `CategoriesController` (authorization there is unchecked), plus most of `ReportService` and both PDF documents.
