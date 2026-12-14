# RMS delivery checklist (backend + frontend)

Tick every box before handover; write the date and your initials. Items marked **[BUSINESS]** need a decision
from the owner or the company, not from engineering: do not guess, get the answer in writing.
References: `INSTALL_BACKEND.md`, `RESTORE_GUIDE.md`, the frontend repo's `INSTALL_FRONTEND.md`.
**This folder is not committed to git. Nothing here was run by the author; adapt where reality differs.**

Customer: ____________  Site: ____________  Installer: ____________  Date: ____________
API version: ____________  Frontend version: ____________  (release 1.0.0: both must read the same; API: `RMS.API.dll` > Details > Product version; frontend: `version` in its `package.json`)
Newest migration applied (`SELECT TOP 1 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC`): ____________  (1.0.0 = `20261118042417_AddLoginLockouts`)
Companion documents: `INSTALL_BACKEND.md`, `SMOKE_TEST.md` (the test to run on the real system), `RESTORE_GUIDE.md`, `RELEASE_NOTES.md` (repo root: what this release does and its known limits: hand a copy to the owner).

## Decisions for the business [BUSINESS]  (settle these first)

| # | Decision | Answer / owner |
|---|---|---|
| B1 | **QZ Tray signing certificate:** buy one (the print prompt disappears) or accept the one-time "untrusted website, remember this decision" prompt on each print PC? | |
| B2 | **QuestPDF licence tier:** the API sets the free Community licence (`Program.cs`). Does the company's / customer's revenue and use qualify? If not, a paid licence is required before selling. | |
| B3 | **Support terms:** hours, response times, who to call, cost, what is out of scope, remote-access method. | |
| B4 | **Data retention:** how long are orders, logs and backups kept; customer-data deletion requests; legal/tax minimums in Sri Lanka. | |
| B5 | **Backup ownership:** who checks backups weekly, who swaps/holds the external drive, whether cloud storage of sales and customer data is allowed, who restores in an emergency. | |
| B6 | **Receipt/tax wording:** tax name and rate, whether prices include tax, company registration/VAT number on the receipt, refund/return text. **Tax rounding:** amounts use banker's rounding (a half-cent such as 1.005 becomes 1.00). Confirm with the client whether round-half-up is wanted. | |
| B7 | Admin account holders and who may have administrator rights on the server PC. | |

## 1. Server preparation
- [ ] Windows fully updated; fixed IP (or DHCP reservation) and a local DNS name that all devices resolve: ____________
- [ ] Time zone = Sri Lanka Standard Time; time sync working (`w32tm /query /status`).
- [ ] Windows power plan: never sleep; automatic restart after power loss enabled in BIOS; UPS fitted (note model).
- [ ] Only named people have administrator rights; restaurant staff use standard accounts. (Service secrets are readable by local administrators.)
- [ ] Disk has free space for 12 months of backups; disk health checked.
- [ ] .NET 10 ASP.NET Core Runtime, Node 24 LTS, VC++ runtime, SQL Server (edition: ______, version: ______), `sqlcmd`, NSSM installed.

## 2. Install order
1. [ ] SQL Server instance running; mixed-mode auth (or the Windows-account alternative).
2. [ ] Create database `RMS` and the `rms_app` login (INSTALL_BACKEND section 4). Password stored in the customer's password manager.
3. [ ] Apply `deploy\out\rms-schema.sql` of **this release** (all 27 migrations; **not** the old `migrations.sql`, which is marked SUPERSEDED); newest migration in `__EFMigrationsHistory` matches the release. Done **outside service hours** (the report indexes block writes briefly; INSTALL_BACKEND 6.1). On a database with real data, the pre-checks of INSTALL_BACKEND 6.1 (`AuditLogs`, and `CUSTOMER_PHONE_CHECK.sql` for duplicate phones) were run first: ____________
4. [ ] Publish folder copied to `C:\RMS\api`; no `appsettings.Development.json` inside.
5. [ ] API service installed (NSSM), environment set **in the service**, started; `/health` = 200 `ok/up`.
6. [ ] Frontend copied to `C:\RMS\frontend`, service installed with `RMS_API_URL` (same origin in the proxy layout); `/config.js` shows the right address.
7. [ ] Reverse proxy + certificate configured (WebSockets on, **no query-string logging**); `https://<name>/` loads from a tablet with no warning.
8. [ ] Firewall: only the ports in INSTALL_BACKEND section 9 are open.
9. [ ] Backup task registered, run once, second copy lands off the PC; test restore done (below).
10. [ ] `deploy\preflight-check.ps1` run: **0 FAIL**; every WARN explained: ____________

## 3. First run: Admin and passwords
- [ ] **Roles check** (before any account is created; also after every restore): `SELECT RoleID, RoleName, LEN(RoleName) AS Len FROM Roles ORDER BY RoleID;` shows exactly five rows: 1 Admin (5), 2 Cashier (7), 3 Waiter (6), 4 Kitchen Staff (13), 5 Storekeeper (11). If any row is missing, nobody can create staff with that role: ask the developer, do not guess a fix.
- **Rule:** Never delete rows from `Roles` or `Staff` on a live database. The foreign keys are ON DELETE CASCADE: deleting a role silently deletes every staff member holding it. Deactivate staff in the Staff screen instead.
- [ ] Started with `Bootstrap__AdminUsername` / `Bootstrap__AdminPassword`; Admin signed in and was forced to change the password.
- [ ] `Bootstrap__AdminPassword` **removed** from the service afterwards and the service restarted.
- [ ] Real staff created (Admin, Cashier, Waiter, Kitchen, Storekeeper as needed) with temporary passwords they must change; no shared accounts.
- [ ] **Demo accounts inactive.** Verify: `SELECT StaffID, Username, IsActive FROM Staff WHERE StaffID <= 4;` shows `IsActive = 0` for all four, and signing in as `admin` / `cashier` / `waiter` / `kitchen` with the old demo passwords fails.
- [ ] `Jwt__Key` is unique to this customer, 48+ characters, and not stored in any file, e-mail or chat.
- [ ] Preflight shows: not `sa`, `Encrypt` on / no `TrustServerCertificate` (or a recorded, accepted exception: ____________).

### Sign-in lockout
- [ ] Schema script applied (table `LoginLockouts` exists); `LoginLockout__*` left at the defaults, or the agreed values written here: ____________
- [ ] Tested with a **test** account: 5 wrong passwords in a row, then the 6th attempt (even with the right password) answers 429 `LOGIN_TEMPORARILY_LOCKED`; an Admin's **unlock** (`POST /api/staff/{id}/unlock`) lets the account in again; the same 429 appears for a made-up username.
- [ ] Owner knows how a locked account is released (Admin unlock, or wait up to 30 minutes) and what to do if the **only** Admin is locked (INSTALL_BACKEND section 7.1).

### Audit log (who did what)
- [ ] Before the schema script: ran the `AuditLogs` pre-check query (INSTALL_BACKEND section 6); it returned 0 rows (if not: stopped and asked the developer).
- [ ] **`DENY UPDATE, DELETE` applied** to the application database user on `dbo.AuditLogs` (INSTALL_BACKEND section 4.1) and the **proof query printed "OK, update refused" and "OK, delete refused"**; SELECT still works. Database user: ____________
- [ ] Signed in as Admin: `GET /api/audit-logs` (or the Audit screen) shows the entries created during the smoke test (staff created, password changed, shift opened/closed, payment, refund, void, discount, settings change); a Cashier / Waiter gets 403.
- [ ] Owner shown how to review voids, refunds and discounts by date, actor and action.
- [ ] **Retention [BUSINESS B4]:** default = keep everything, no automatic deletion (about 250 MB a year for a busy site). Agreed: ____________ (annual CSV export by an administrator is the only recommended trim).
- [ ] The log is empty at go-live: the data-reset script deletes test-period audit rows (the customer's trail starts at go-live).

## 4. Settings (Admin > Settings)
- [ ] Restaurant name correct (it prints on receipts).
- [ ] Kitchen mode chosen and explained to the kitchen: ____________
- [ ] Receipt format (e.g. Thermal 80mm) and KOT format match the printers.
- [ ] Auto-print receipt: ____ ; auto-print KOT: ____ (decided with the owner).
- [ ] Tax settings: name, rate, one active setting; wording agreed [BUSINESS B6]. Print a bill and check the tax line, total and rounding by hand.
- [ ] Menu, categories, modifiers, tables, discounts, expense categories loaded and checked by the owner (spelling, prices, availability).
- [ ] Inventory items and opening stock counted and entered (if the stock module is used).

## 5. Printers
**Server printing (Print from server = on), see INSTALL_BACKEND.md "Server-side printing":**
- [ ] Printers plugged into the API PC and installed for all users (`Get-Printer` shows them as Local).
- [ ] Settings > Server printers: Kitchen, Bar, Receipt chosen; **Test print** works for each; switch turned on.
- [ ] All browser tabs reloaded after the upgrade.
- [ ] One dine-in order, one takeaway payment and one cancellation printed with no print page open.
- [ ] Printer unplugged on purpose: the failure alert appears, and Retry prints after reconnecting.

**Browser printing (Print from server = off), per device:**
For each till / kitchen / bar PC: QZ Tray installed and running, correct printer chosen in Printer Setup, "Remember this decision" ticked [B1], test receipt and test KOT printed, paper width right, cutter and cash-drawer kick working.

| Device | Role | Printer | QZ allowed | Test receipt | Test KOT |
|---|---|---|---|---|---|
| | | | [ ] | [ ] | [ ] |

## 6. Tablets and devices
- [ ] Each tablet opens `https://<name>/` with a trusted certificate; screen never sleeps while charging; battery-saver off for the browser; chargers in place.
- [ ] Each device's time zone/clock correct; saved as a home-screen shortcut if used as kiosk.
- [ ] Wi-Fi coverage checked at every table and the kitchen (walk the room with a tablet and place an order).

## 7. Shift opening
- [ ] Cashier opens a shift with the real opening float; the cash drawer count is recorded.
- [ ] Trading-day and business-day-start hour (`Restaurant__BusinessDayStartHour`) match how the restaurant counts a "day".

## 8. Scripted smoke test (do this on the real system, with test data, BEFORE the data reset)
**The full step-by-step version is `SMOKE_TEST.md` (about 45 minutes, per role, with a tick box per step). Run it,
attach the ticked copy, and use the list below as the summary.** Use a dedicated test table and a test customer.
Note order numbers.
1. [ ] **Waiter** signs in on a tablet, opens a table, adds items with a modifier, sends to kitchen.
2. [ ] **Kitchen** screen shows the ticket immediately (live update, no refresh); accept, mark ready; the waiter sees it ready.
3. [ ] **Waiter** adds an item and sends again: a second ticket appears; voids one item: it shows as voided (reason required).
4. [ ] **Cashier** opens the bill: subtotal, discount, tax, total are correct by hand; applies a discount; splits or takes a cash payment, then a card payment on another order.
5. [ ] Receipt prints; wording and tax line correct [B6]; invoice number present and sequential.
6. [ ] **Refund** a payment (partial or full): refund recorded, cash expected in the shift changes.
7. [ ] **Expense** recorded and visible in the summary.
8. [ ] **Shift close:** expected cash = opening float + cash sales + cash-in − cash-out − cash refunds (**recorded expenses are NOT deducted**: cash taken from the drawer for an expense must also be recorded as cash-out); enter counted cash; the variance is what you expect and a reason is required when it differs.
9. [ ] **Reports** (Admin): sales for today include the test orders and the totals match the receipts.
10. [ ] Kill the network on one tablet for a minute, restore it: the tablet reconnects and shows current data.
11. [ ] **Reports (Admin):** the day's summary, payment-method and staff reports match the test orders; a refund made today shows in the refunds report. (`REPORT_CROSSCHECK.sql` in the source repo is the developer's cross-check; it is not needed on site.)
12. [ ] **Audit log (Admin):** the test actions above (shift open/close, discount, void, refund, settings change, staff change) each appear with the right user, time and action; a Cashier cannot open the screen.
13. [ ] **Lockout and unlock:** 5 wrong passwords on a **test** account lock it (HTTP 429 `LOGIN_TEMPORARILY_LOCKED`, the sign-in page shows "Too many attempts. Try again in N minutes."); **Staff > Unlock** lets it in again; a made-up username behaves the same.

## 9. Role access checks
Sign in as each role and confirm both what works and what is refused.

| Role | Must work | Must be refused |
|---|---|---|
| Waiter | Create/edit own table orders, send to kitchen, customers (create/look up) | Payments, refunds, reports, settings, staff, menu editing |
| Kitchen | See and update tickets; menu availability | Orders editing, payments, reports, staff |
| Cashier | Orders, payments, refunds, shifts, expenses (record), customers | Staff management, settings, menu editing, reports |
| Storekeeper | Inventory, GRN, stock issues | Payments, orders, staff |
| Admin | Everything above, reports (sales, payments, categories, items, staff, discounts, refunds, voids, kitchen timing, reservations), settings, staff (create, reset password, deactivate, **unlock**), **audit log** | |

- [ ] Verified with a real account of each role (a refused action shows a clear message, not an error page).
- [ ] An Admin deactivating a user ends that user's session within about 20 seconds (try it).

## 10. Time zone display
- [ ] Order times on screen, receipts, KOTs and reports show Sri Lanka local time (Asia/Colombo, UTC+05:30).
- [ ] An order placed at about midnight lands on the correct business day (try near the day boundary or with `BusinessDayStartHour`).

## 11. Backups
- [ ] `backup.log` shows a successful run today (verified, compressed or the logged fallback).
- [ ] A copy exists **off the PC** [B5]; owner named: ____________
- [ ] **Test restore done** (RESTORE_GUIDE section A) from the off-machine copy: `RMS_verify` checked, then dropped. Date: ______
- [ ] Owner knows what a backup is, where it is, and what is lost if the PC dies (everything since the last copy).

## 12. Clearing the test data (only after the smoke test and the owner's sign-off)
- [ ] Fresh verified backup taken **and** its location written down.
- [ ] API stopped.
- [ ] `deploy\go-live-data-reset.sql` reviewed line by line by two people; `@ExpectedDatabase` and `@ConfirmBackupTaken` set; `@CustomerCreatedSince` / `@StockMovementsSince` set only if wanted; run once with the default **ROLLBACK** and the row counts read.
- [ ] Only then run again with `COMMIT`. API started; `/health` ok; next order is order 1 of the day.
- [ ] Physical stock count entered (the script does not recalculate stock). Invoice counter decision recorded (default: left alone).

## 13. Final checks
- [ ] `deploy\preflight-check.ps1`: 0 FAIL.
- [ ] Restart the server PC once: both services start by themselves, `/health` ok, tablets reconnect.
- [ ] Certificate expiry date noted: ____________ ; Windows licence/updates plan agreed.
- [ ] Firewall rules reviewed; nothing forwarded from the router to the internet.

## 14. Handover
- [ ] Admin training done (staff, menu, tax, settings, shift close, reports, password resets, what to do if a tablet disconnects).
- [ ] Printed one-page quick guide per role left on site.
- [ ] Where things are written down for the customer: install folder `C:\RMS\`; logs `C:\RMS\api\logs\` and `C:\RMS\frontend\logs\`; backups `____________`; proxy logs `____________`.
- [ ] Credentials handed over **in person / by the customer's password manager**, never e-mail or chat: Admin login; the `rms_app` SQL password; the server administrator account. Installer's temporary access removed.
- [ ] `RELEASE_NOTES.md` explained to the owner, including its **known limitations** and the business items still open (B1 to B7 above).
- [ ] Support contact and hours given [B3]: ____________ ; emergency steps: restart service (`nssm restart RMS-API`), check `/health`, call.
- [ ] Customer signed: ____________  Date: ____________
