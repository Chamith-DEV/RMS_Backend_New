# RMS release notes: version 1.0.0

Not committed. Written for the owner and the installer, in plain language. Technical detail is in
`deploy/INSTALL_BACKEND.md`; the step-by-step test of an installation is `deploy/SMOKE_TEST.md`.

**Version:** 1.0.0 for both parts. Backend: `Directory.Build.props` (shown in the properties of `RMS.API.dll`).
Frontend: `version` in its `package.json` (must be set to 1.0.0 in the frontend repo).
**Database:** 27 migrations; the newest is `20261118042417_AddLoginLockouts`.

> **Honest status.** This release has been built and reviewed, but the author did not run it against a real
> customer installation, a real thermal printer, or a live database in the final stage. The smoke test exists to
> find what that missed. Treat the first installation as a rehearsal.

---

## What the system does, by person

### Waiter
- Sees the tables and their state (free, occupied, reserved, cleaning) and opens an order for a table or for a
  takeaway.
- Adds menu items with modifiers (for example "no onion", "extra cheese") and special instructions.
- Sends the order to the kitchen; can add more later (a second kitchen ticket is made).
- Removes an item that was already sent by **voiding** it with a reason (it stays visible, marked void).
- Sees ready tickets live, without refreshing.
- Changes their own password.

### Cashier
- Everything about bills: shows the bill with subtotal, discounts, tax and total; applies or removes an order
  discount or a discount on one item; takes **cash, card or QR**, **partial and split payments**.
- Takes a **refund** (full or partial) with a reason.
- Opens a **shift** with a cash float, records cash in and cash out, and **closes the shift** with a counted
  amount; a **difference** needs a reason.
- Records **expenses** (and voids a wrong one with a reason).
- Manages **reservations** and **customers** (look up by phone, create).
- Prints receipts (invoice number, tax line, wording from the settings) and kitchen tickets.
- Sees closed order history for the day.

### Kitchen
- A **kitchen screen** (Display mode): new tickets appear at once; accept, then mark ready; voided items are
  flagged so nothing is cooked by mistake.
- Or **PrintOnly mode**: no screen; tickets print at the station (print station screen).
- Can mark menu items unavailable.

### Storekeeper
- Stock items with quantities and a low-stock list and alerts.
- Receives deliveries (**goods receipts**) and can **reverse** one with a reason.
- **Stock issues** (stock leaving for the kitchen) and **stock adjustments** (corrections after a count).

### Admin (the owner or manager)
- Everything above, plus:
- **Dashboard** with today's sales and open work.
- **Menu**, categories, **modifiers**, **tables**, **discounts**, **tax rate**, and **settings** (restaurant name,
  kitchen mode, receipt and ticket format, auto-print).
- **Staff**: create staff with a role, change a role, deactivate and reactivate, reset a password (the person must
  choose a new one at the next sign-in). **A person locked out after too many wrong passwords can be unlocked.**
- **Reports**: sales summary and trend, by payment method, by category, best and worst selling items, staff
  performance, discounts given, refunds, voids, kitchen timing, reservations.
- **Audit log**: who did what and when (staff changes, voids, refunds, discounts, shifts, cash movements,
  expenses, stock adjustments, tax and settings changes, sign-in locks), with filters. It cannot be edited or
  erased from the application.

### Safeguards that apply to everyone
- Passwords are stored securely and must be strong; the first Admin must change the temporary password.
- **Sign-in lockout:** 5 wrong passwords for one username within 10 minutes locks that username for 5 minutes
  (then 10, 20, 30 for repeats). It works the same for names that do not exist.
- A deactivated person is signed out within about 20 seconds.
- Money is calculated by the server; the tax and discounts on a paid bill are frozen and do not change when the
  tax rate changes later.
- Times follow Sri Lanka time (business day starts at midnight unless configured otherwise).

---

## New since the first handover draft (technical changes worth knowing)
- **Audit log** with an append-only protection in the database (needs the one-time `DENY` step).
- **Sign-in lockout** per username, and the **Unlock** action for Admins.
- **Staff management** (create, roles, reset, deactivate) and settings screens.
- **Report improvements:** weekly, monthly and yearly summaries (by week start day, month, year) with payment-method
  totals and a day/month breakdown; a filtered, paged **transactions** report with totals; **"with-totals"**
  versions of the list reports so screens need no arithmetic; **report indexes** for speed.
- **Report fixes you will notice if you compared with an earlier build:**
  - Days (or months) that only have refunds now appear in the day-by-day list (with zero sales).
  - **Staff performance** revenue now counts only payments made inside the chosen dates (before, an order paid
    partly outside the dates was counted in full), so its total equals the sales summary for the same dates.

---

## Known limitations (tell the owner)

**Money and shifts**
- **No cash-drawer link for expenses.** An expense is recorded and reported, but it does not reduce the shift's
  expected cash by itself. Cash taken out of the drawer for an expense must also be recorded as **cash out** in the
  shift, or the closing difference will look wrong.
- Stock quantities are a running balance. After clearing test data the balance is **not** recalculated: do a
  physical count and enter it.
- The invoice number sequence is kept when test data is cleared (a gap, never a duplicate).

**Reports (read before comparing numbers)**
- "Gross sales" **includes the reservation fee** (an extra field shows it separately); "net revenue" is the
  **grand total collected including tax**, not a figure without tax.
- Refunds count on the day the refund was made, not the day of the sale, so a day can show negative sales after
  refunds.
- An order paid partly on two days counts as an order on **both** days; a week or month counts it once.
- Revenue by category and by item ignores order-level discounts and tax (it will not add up to net revenue).
- The voids report's "lost value" ignores modifiers; the "with-totals" version adds a field that includes them.
- The weekly, monthly and yearly sales reports and the paged Transactions report have screens in the Reports area (Weekly Sales, Monthly Sales, Yearly Sales, Transactions). The "with-totals" lists have **no screens yet**; they can be used through the API only.

**Printing**
- Without a purchased **QZ Tray signing certificate** each print PC shows an "untrusted website" prompt once;
  the installer ticks "Remember this decision". Decision B1 below.
- **Thermal printers must be tested on the customer's exact model** (paper width, cutter, cash-drawer kick, special
  characters). Only a PDF printer was reasoned about, not a real device.
- Tablets without QZ Tray cannot print directly: decide which devices print.

**Security and operations**
- **Lockout can be abused:** someone who can reach the sign-in page can keep a *known* username locked by sending a
  few wrong passwords every half hour. Keep the sign-in page on the restaurant network; an Admin can always
  unlock, and the install guide has a recovery for a locked-out only Admin.
- Demo-account password hashes still exist in the database and source history; the accounts are **deactivated**
  at first start, not deleted. A development signing key that was once committed is rejected at startup, and each
  customer needs its own new key.
- The audit log does **not** record: creating orders, adding items, sending to the kitchen, table status changes,
  modifiers, menu item edits other than price and availability, and customers. Payments and refunds are linked to
  the order or payment, not to a payment id of their own.
- One server, one database: there is no fail-over. A backup on the same disk is not a backup: the second copy must
  leave the PC (`RESTORE_GUIDE.md`).
- SQL Server Express limits: 10 GB per database; no SQL Agent (backups use a Windows scheduled task).
- Nothing in the delivery kit (`deploy/`) has been run on a clean PC.
- 60 automated tests in RMS.Tests (run with dotnet test RMS.slnx, offline, no database needed); all pass. They cover billing and tax snapshots, password rules, sign-in lockout, the 20-second staff-access cache, and the report figures. Not covered: payment, split-payment and refund rules, concurrent use, the cache's 20-second expiry, and most other services. These were checked by hand only (deploy/SMOKE_TEST.md).
- Deleting a role or staff row directly in the database cascades silently (ON DELETE CASCADE on Staff.RoleID and RolePermissions.RoleID). Planned for 1.0.1: change to RESTRICT, add a startup check for the five role names, and return a distinct ROLE_NOT_CONFIGURED error. RolePermissions is not read by any code; authorization uses role names only.

---

## Business items still open [BUSINESS]
These need an answer from the owner or the company, in writing (see `DELIVERY_CHECKLIST.md`):

| # | Decision |
|---|---|
| B1 | QZ Tray signing certificate: buy one, or accept the one-time prompt on each print PC. |
| B2 | QuestPDF licence tier: the free Community licence is set; does the company's revenue and use qualify? If not, a paid licence is needed before selling. |
| B3 | Support terms: hours, response times, contacts, price, what is out of scope, remote-access method. |
| B4 | Data retention: how long orders, logs, **audit rows** and backups are kept; deletion requests; legal and tax minimums in Sri Lanka. (Default: keep everything.) |
| B5 | Backup ownership: who checks backups, who holds the external drive, whether cloud storage of sales and customer data is allowed, who restores in an emergency. |
| B6 | Receipt and tax wording: tax name and rate, whether prices include tax, registration or VAT number on the receipt, refund text. Tax rounding: amounts use banker's rounding (a half-cent such as 1.005 becomes 1.00). Confirm with the client whether round-half-up is wanted. |
| B7 | Who holds Admin accounts and who may have administrator rights on the server PC. |

---

## Upgrading from an earlier build
1. Back up first (`deploy/RESTORE_GUIDE.md`); stop the API.
2. Run the pre-checks and apply `deploy/out/rms-schema.sql` as described in `INSTALL_BACKEND.md` section 6, **outside
   service hours** (new indexes block writes for a moment).
3. After the schema: apply the audit-log `DENY` (INSTALL_BACKEND 4.1) if it was never applied.
4. Start the API, check the version, and run the short update form of `deploy/SMOKE_TEST.md`.
5. The old `deploy/migrations.sql` is superseded and must not be used.
