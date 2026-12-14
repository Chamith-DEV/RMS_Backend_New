# RMS smoke test: a fresh install, by role (about 45 minutes)

For the person who has just installed version 1.0.0 (`INSTALL_BACKEND.md`, the frontend guide) and wants to
prove it works before the owner sees it. Print it, tick each box, write what you saw when something differs.
**This folder is not committed to git. The author has not run this procedure on a real installation**: if a
step's wording does not match what is on screen, note it and tell the developer.

How to read a step: **do** → **Expect**. Anything that does not match is a failure: stop, write it in the
"Problems" box at the end, and do not hand over until it is resolved or accepted by the owner.

Sidebar: where a step says to open a screen by name (Tables, Orders, Kitchen, Shifts, Expenses, Menu, Inventory,
Staff, Reports, Audit Log, Settings), click that item in the sidebar. The items are grouped under **Service**,
**Cashier**, **Menu and stock**, **People**, **Insights** and **System**, and each role sees only its own groups,
so an item missing for a role is expected, not a fault.

Installer: ____________  Site: ____________  Date: ________  API version: ______  Frontend version: ______
Newest migration (`SELECT TOP 1 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC`): ____________

Use only **test data** (names starting `TEST`). Nothing here is deleted afterwards: the test data is cleared by
`go-live-data-reset.sql` (`DELIVERY_CHECKLIST.md` section 12), **after** this test and the owner's sign-off.

| Part | What | Minutes |
|---|---|---|
| 0 | Preparation | 3 |
| 1 | First run: Admin, demo accounts, test staff | 7 |
| 2 | Settings: tax, receipt wording, kitchen mode | 4 |
| 3 | Waiter and Kitchen, kitchen mode **Display** | 6 |
| 4 | Kitchen mode **PrintOnly** | 3 |
| 5 | Cashier: payments, refund, shift close with a difference | 8 |
| 6 | Storekeeper | 2 |
| 7 | Admin: reports, cross-check, audit log | 5 |
| 8 | Lockout and unlock | 3 |
| 9 | Printers: PDF printer and a real thermal printer | 3 |
| 10 | Backup and restore check | 4 (plus the restore running) |

---

## 0. Preparation (3 min)
- [ ] The API service is running; `Invoke-WebRequest http://127.0.0.1:5277/health -UseBasicParsing` → **Expect** `200`, `"status":"ok","database":"up"`.
- [ ] A tablet or PC browser opens `https://<name>/` (or the address of this site) → **Expect** the sign-in page, no certificate warning.
- [ ] Have ready: the temporary Admin password from the installer's notes (never write it here), a second device (a tablet) for the Waiter, one PC with QZ Tray for printing, a PDF printer ("Microsoft Print to PDF"), and the real thermal printer.
- [ ] A scratch file or paper for order numbers and amounts. You will compare reports with them in part 7.

## 1. First run: Admin, demo accounts, test staff (6 min)
- [ ] **Roles check (do this first, before any account is created).** In SSMS (read-only): `SELECT RoleID, RoleName, LEN(RoleName) AS Len FROM Roles ORDER BY RoleID;` → **Expect exactly five rows:** 1 Admin (5), 2 Cashier (7), 3 Waiter (6), 4 Kitchen Staff (13), 5 Storekeeper (11), where the number in brackets is `Len`. If any row is missing or spelled differently, nobody can create staff with that role ("That role is not valid"). **Stop and ask the developer; do not insert or edit rows to guess a fix.**
- [ ] Sign in as the **bootstrap Admin** with the temporary password → **Expect** you are forced to choose a new password before anything else.
- [ ] Choose a new strong password (store it in the customer's password manager) → **Expect** you land on the Dashboard; the old password no longer works.
- [ ] `Bootstrap__AdminPassword` has now been **removed** from the service and the API restarted (INSTALL_BACKEND section 7, step 3). Tick when done: [ ]
- [ ] **Demo accounts are inactive.** In SSMS (read-only): `SELECT StaffID, Username, IsActive FROM Staff WHERE StaffID <= 4;` → **Expect** `IsActive = 0` for all four.
- [ ] Try to sign in as `admin` / `cashier` / `waiter` / `kitchen` with the old demo passwords (do not type them here) → **Expect** "Invalid username or password" every time.
- [ ] **Staff** screen → create four test staff, each with a temporary password: `testwaiter` (Waiter), `testcashier` (Cashier), `testkitchen` (Kitchen Staff), `teststore` (Storekeeper) → **Expect** each appears in the list, active, "must change password".
- [ ] Sign in as `testwaiter` on the tablet with its temporary password → **Expect** a forced password change; after changing, the Tables screen. Do the same later for the other three when you first use them.

## 2. Settings: tax, receipt wording, kitchen mode (4 min), as Admin
- [ ] **Settings**: restaurant name is the customer's real name; receipt format and ticket format match the printers (e.g. Thermal 80 mm) → **Expect** saving works; a refresh shows the saved values.
- [ ] Tax setting: name, rate and wording agreed with the owner [B6]. Hand-check: a bill of Rs 1,000 shows the tax and total you calculate yourself (including whether prices include tax) → **Expect** the same figures, rounded the way the owner expects.
- [ ] **Kitchen mode** = **Display** for now, auto-print as agreed.
- [ ] Menu, categories and tables the owner needs exist, or create `TEST` items: one item with a modifier, one without, a table `T-TEST`.

## 3. Waiter and Kitchen, mode Display (6 min)
- [ ] Waiter (`testwaiter`, tablet): open table `T-TEST`, start an order → **Expect** it appears under Orders.
- [ ] Add 2 items, one **with a modifier** (and a special instruction) → **Expect** the bill total updates immediately.
- [ ] **Send to kitchen** → **Expect** a kitchen ticket is created.
- [ ] Kitchen (`testkitchen`, another browser): **Kitchen** screen → **Expect** the ticket appears **without refreshing**, with the modifier and instruction.
- [ ] Kitchen: **Accept**, then **Ready** → **Expect** on the waiter's tablet the order shows ready, live.
- [ ] Waiter: add a third item and send again → **Expect** a **second** ticket (only the new item).
- [ ] Waiter: **void** one already-sent item with a reason → **Expect** a reason is required; the item shows as voided; the kitchen screen flags it; the total drops.
- [ ] Takeaway: start a takeaway order, add an item → **Expect** the kitchen ticket is only sent after payment (takeaway pay-first rule) or as the owner's setting says.
- [ ] Disconnect the waiter's tablet from Wi-Fi for a minute, reconnect → **Expect** it shows current data without signing in again.

## 4. Kitchen mode PrintOnly (3 min)
- [ ] Admin: **Settings** → kitchen mode **Print only**, save.
- [ ] Waiter: new order, add an item, send to kitchen → **Expect** a ticket **prints at the print station** (PDF printer is fine for now), and **no ticket appears** on the Kitchen screen.
- [ ] Kitchen user: **Print Station** screen shows the printed ticket; the Kitchen screen is not available/used.
- [ ] Admin: set the mode **back** to the owner's choice: ____________

## 5. Cashier: bill, payments, refund, shift close (8 min)
- [ ] Cashier (`testcashier`): **Shifts** → open a shift with a float of Rs 5,000 → **Expect** the shift is open; a second open shift for the same cashier is refused.
- [ ] Open the test order's bill → **Expect** subtotal, discount, tax and total match your hand calculation. Apply a **discount** (order level, then remove it, then one item-level) → **Expect** totals update; removing it restores the total.
- [ ] **Split payment:** pay half in **cash**, the rest by **card** → **Expect** two payments; the order becomes paid only after the second; the receipt shows both.
- [ ] Receipt: invoice number present and sequential; wording, tax line and total correct [B6] (compare with part 2).
- [ ] A second test order paid fully by **QR** → **Expect** paid, receipt printed.
- [ ] **Refund** part of one payment with a reason → **Expect** the refund is recorded and the shift's expected cash changes **only if it was a cash refund**.
- [ ] Record **cash in** Rs 500 and **cash out** Rs 200 with reasons → **Expect** both listed on the shift.
- [ ] Record an **expense** (Rs 300, a category) → **Expect** it is listed. (Known limitation: expenses do **not** reduce expected cash; if cash left the drawer for it, also record a cash-out.)
- [ ] **Close the shift** with a counted amount that is **Rs 50 off** the expected cash → **Expect** the screen shows the expected amount (= float + cash sales + cash in − cash out − cash refunds), the difference of 50, and requires a **reason** before closing.
- [ ] Write down: expected ______  counted ______  difference ______.
- [ ] Try the payments screen as `testwaiter` → **Expect** it is refused with a clear message.

## 6. Storekeeper (2 min)
- [ ] `teststore`: **Inventory** → add a `TEST` stock item (or use an existing one) → **Expect** it is listed with its quantity.
- [ ] Receive a delivery (**goods receipt**), then a **stock issue**, then an **adjustment** with a reason → **Expect** the quantity changes each time by the right amount; **Low Stock** lists items under their reorder level.
- [ ] Try **Orders** or payments as `teststore` → **Expect** refused.

## 7. Admin: reports, cross-check, audit log (5 min)
- [ ] **Reports** (sidebar, **Insights**) opens the **Reports hub**. Choose the period **Today** (then try **This week**, **This month** and **This year**) → **Expect** four KPI cards: **Net revenue**, **Orders**, **Average order** and a **Refunds** link card, and below them the report cards. For Today, **Net revenue** and **Orders** equal the **Sales summary** for the same period (next step), **Average order** matches the Sales summary page for the same period, and the **Refunds** card opens the Refunds report. The same equality holds for each other period.
- [ ] Open the **Sales summary** card for today → **Expect** the number of orders and the totals match the receipts you noted in part 5 (net revenue = the sum of what was collected, **including tax**, before refunds; refunds shown separately), and the same figures as the hub's KPI cards for Today.
- [ ] **Payment Method**: cash / card / QR totals match the payments you took (the split order is counted in both methods).
- [ ] **Refunds**, **Voids**, **Discounts**, **Staff Sales Performance**, **Best-Selling Items**: each shows your test activity once; totals at the bottom add up by hand.
- [ ] **Cross-check against the database (read-only).** Copy `REPORT_CROSSCHECK.sql` from the source repo to this PC, open it in SSMS, set the year, month, `@Day` (today) and `@OffsetMinutes` = 330 (Sri Lanka), run it → **Expect** section A: every money row `Diff = 0`; section E: the same numbers as the Sales summary for today; section G: the staff total equals the summary's net revenue. Tick [ ] done, or [ ] skipped (record why): ____________
- [ ] **Audit Log** → **Expect** one entry for each: staff created, password changed, shift opened, discount applied/removed, item voided, payment (full and partial), refund, cash in, cash out, shift closed, expense created, settings changed (and the kitchen-mode changes) → each with the right **user**, time and a plain summary, and **no password or secret anywhere**.
- [ ] Filter the audit log by user and by action → **Expect** only matching rows, newest first.
- [ ] Sign in as `testcashier` and try the Audit Log and Reports addresses → **Expect** refused (403 or hidden).
- [ ] The database **DENY** works: run the proof query of `INSTALL_BACKEND.md` section 4.1 → **Expect** "OK, update refused" and "OK, delete refused". [ ]
- [ ] **Weekly**, **Monthly** and **Yearly** (tabs inside the **Sales summary** area) and the **Transactions** report card: choose today's week, month and year on the tabs, and today's date for Transactions → **Expect** each shows your test sales, and the **net revenue** for today matches the **Sales summary** (the Transactions totals row for today equals it; its "Showing X to Y of total" count equals the number of test orders). A day with only refunds, if you have one, shows 0 orders and a negative "Net after refunds". Tap a row in Transactions → **Expect** its payments listed.

## 8. Lockout and unlock (3 min)
Use the **test** account `testcashier`. Note: the per-IP limit allows 5 sign-in requests a minute from one device,
so do it in two steps.
- [ ] On the sign-in page, enter `testcashier` with a **wrong** password **5 times** → **Expect** "Invalid username or password" each time.
- [ ] Wait **one full minute**, then try again with the **correct** password → **Expect** "Too many attempts. Try again in N minutes." (HTTP 429 `LOGIN_TEMPORARILY_LOCKED`, about 5 minutes) and a disabled Sign in button counting down, **even with the right password**. ("Too many attempts, try again in a minute." is the separate per-IP limit.)
- [ ] Do the same with a made-up name like `nosuchuser` (5 wrong, wait a minute, 6th) → **Expect** the identical message.
- [ ] Admin: **Staff** screen → `testcashier` shows as locked → **Unlock** → **Expect** "Account unlocked." and a normal sign-in now works.
- [ ] Audit Log → **Expect** one `ACCOUNT_LOCKED` for `testcashier` and one `ACCOUNT_UNLOCKED` (by the Admin); nothing for `nosuchuser`.
- [ ] Reset test: lock `testcashier` again, then as Admin **reset its password** → **Expect** it signs in with the new temporary password immediately (and must change it).
- [ ] The installer knows the **break-glass** for a locked sole Admin (INSTALL_BACKEND 7.1: wait, another Admin, or delete one row in `LoginLockouts`). [ ]

## 9. Printers (3 min), on each print PC
- [ ] QZ Tray is running; first print shows the "untrusted website" prompt → tick **Remember this decision**, Allow [B1].
- [ ] **PDF printer** ("Microsoft Print to PDF"): print a receipt and a kitchen ticket → **Expect** both PDFs: restaurant name, items, modifiers, tax line, invoice number, totals; the text fits the page; nothing cut off.
- [ ] **Real thermal printer**: **Printer Setup** → choose the printer → test receipt and test ticket → **Expect** correct paper width (no wrapped or clipped lines), readable text, the **cutter** cuts, the **cash-drawer kick** opens the drawer (if fitted), and a long item name wraps sensibly. Model tested: ____________
- [ ] Print a real receipt and ticket for the test order from the orders screen → **Expect** the same result as the test print.

## 10. Backup and restore check (4 min + restore time)
- [ ] Run the backup now: `Start-ScheduledTask -TaskName "RMS Database Backup"`, then read `D:\RMSBackups\backup.log` (use the real path) → **Expect** a successful, verified run with the time of just now.
- [ ] A **second copy** exists **off this PC** (the other drive or folder) [B5]: path ____________
- [ ] **Practice restore** (RESTORE_GUIDE section A): run the dry run, then the real one into a **new name** `RMS_verify` → **Expect** `RESTORE VERIFYONLY` passes, `DBCC CHECKDB` clean, and the row counts include today's test orders (`SELECT TOP 20 * FROM RMS_verify.dbo.Orders ORDER BY OrderDateTime DESC;`).
- [ ] Drop the copy only when sure it is the copy: `DROP DATABASE [RMS_verify];` → live data untouched. [ ]

---

## Result

| | |
|---|---|
| All boxes ticked | [ ] yes  [ ] no, see Problems |
| Problems found (what, where, who fixes it, accepted by the owner?) | |
| Test data cleared afterwards with `go-live-data-reset.sql` (after sign-off) | [ ] |
| Tested by / signature / date | |

---

<!-- ====== BEGIN OPTIONAL APPENDIX A: API checks for the report lists that have no screen yet (with-totals).
     DELETE FROM THIS LINE TO THE END MARKER once the Reports screens use these endpoints. ====== -->

## Appendix A (optional): API checks for the report lists that have no screen yet (with-totals) (5 min)

Only needed for the 'with-totals' lists, which have no screen yet. Admin token in `$ADMIN`; `$B` is the API address
(`http://127.0.0.1:5277` on the server). Never paste a real token into a document or chat.

```powershell
$B = "http://127.0.0.1:5277"; $H = @{ Authorization = "Bearer $env:ADMIN_TOKEN" }   # set $env:ADMIN_TOKEN yourself, from the sign-in response
$d = (Get-Date).ToString("yyyy-MM-dd")
```

- [ ] Errors: `pageSize=500` → **Expect** 400 `INVALID_PARAMETER`; a range over 366 days → 400 `DATE_RANGE_TOO_LARGE`.
- [ ] A "with-totals" list, e.g. `.../refunds/with-totals?startDate=$d&endDate=$d` → **Expect** `items` (the refund of part 5) and `totals.totalAmount` equal to it.
- [ ] With a Cashier's token, any of the above → **Expect** 403.

<!-- ====== END OPTIONAL APPENDIX A ====== -->
