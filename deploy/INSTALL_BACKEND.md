# RMS backend (API): Windows install guide

For the person installing the API on a customer Windows Server or Windows 10/11 PC.
The web app is installed separately: see `INSTALL_FRONTEND.md` in the frontend repo (it is referenced here, not copied).
**This folder (`deploy/`) is not committed to git.**
**Release covered by this guide: version 1.0.0** (backend: `Directory.Build.props`; frontend: `version` in its
`package.json`: keep the two equal). Related documents: `SMOKE_TEST.md` (manual test of a fresh install),
`DELIVERY_CHECKLIST.md` (handover sign-off), `RESTORE_GUIDE.md`, and `RELEASE_NOTES.md` in the repo root.

> **Honest status:** nothing in this guide, and none of the scripts in `deploy/`, has been run by the author.
> Every command was written from the code and from documentation. Rehearse the whole procedure once on a
> staging PC before the first customer. Items that depend on what could not be tested are marked **(untested)**.

Never write a secret (password, JWT key, connection string) into a file in the repo, a ticket, a chat or
this guide. Examples below use `<PLACEHOLDERS>`.

---

## 1. Recommended layout

```
 Tablets / tills (browsers)
          │  https://rms.<customer>.local        (ONE address, ONE origin)
          ▼
 Reverse proxy on the server (IIS + URL Rewrite + ARR, or nginx), TLS ends here
   /          → http://127.0.0.1:3000   frontend (Node 24 service)
   /api/*     → http://127.0.0.1:5277   API (Kestrel, HTTP, localhost only)
   /hubs/*    → http://127.0.0.1:5277   API SignalR (WebSockets enabled)
          │
          ▼
 SQL Server (same machine, or another machine on the LAN, port 1433)
```

Why this layout: the browser sees one origin, so there is **no CORS** (`Cors__AllowedOrigins` stays empty),
**no mixed content** (everything is https) and tablets need to trust only **one** certificate. The API and
the frontend listen on `127.0.0.1` only, so nobody can reach them without going through the proxy.

The **two-origin alternative** (frontend on one port, API on another, CORS between them) is in section 12.

## 2. Prerequisites

| Item | Assumption / note |
|---|---|
| Windows | Windows Server 2019/2022 or Windows 10/11, 64-bit, patched. |
| .NET 10 | **ASP.NET Core Runtime 10 (x64)**. Running as a service with NSSM does not need the IIS "Hosting Bundle"; the Hosting Bundle also contains the runtime, so installing it is fine. Check: `dotnet --list-runtimes` shows `Microsoft.AspNetCore.App 10.x`. |
| Visual C++ runtime | Latest "VC++ Redistributable x64" (the PDF library QuestPDF ships a native component). **(untested on a clean PC)** |
| SQL Server | **SQL Server 2019 or later, Express or Standard**, assumed. The author did not verify the minimum version supported by the EF Core version in use; test on the exact version the customer has. Express limits: 10 GB per database, 1 GB RAM, no SQL Agent (that is why backups use a Windows Scheduled Task, section 8). |
| SQL tools | `sqlcmd` (ODBC sqlcmd 18, or go-sqlcmd) on the server, for the migration script and the backup scripts. SSMS is optional. |
| NSSM or WinSW | To run the API as a service (section 10). |
| Reverse proxy | IIS (URL Rewrite + ARR + WebSocket Protocol feature) or nginx for Windows. |
| Certificate | See section 11. |

## 3. Build and publish (on the build machine)

```powershell
dotnet publish RMS.API\RMS.API.csproj -c Release -r win-x64 --self-contained false -o publish\api
```

* Framework-dependent (needs the runtime from section 2). Add `--self-contained true` only if you cannot
  install the runtime on the customer PC; the folder becomes much larger.
* The build carries the version from `Directory.Build.props` (1.0.0). To check a deployed copy: right-click
  `RMS.API.dll` > Properties > Details > "Product version". Write it on the handover form.
* Do **not** copy `appsettings.Development.json` to the customer (it is git-ignored and holds development
  credentials). Check the published folder: it must not contain it. If it does, delete it.
* Copy the folder to the customer PC, for example `C:\RMS\api`. Keep the version number in your handover notes.

## 4. SQL Server: database, logins and permissions

**Verified from the code (`RMS.API/Program.cs`):** the API **does not apply migrations at startup** (no
`Migrate()` / `EnsureCreated()` call). Therefore the schema is created and updated only by the script in
section 6, and the **running API never needs schema-changing rights**. Use **two accounts**:

| Account | Used for | Rights |
|---|---|---|
| **Migration account** (a DBA / installer Windows login, or a SQL login used only during install and updates) | Creating the database and running the schema script | `db_owner` on the RMS database (or `db_ddladmin` + `db_datareader` + `db_datawriter`; `db_owner` is simplest). Needs `CREATE DATABASE` once (e.g. `dbcreator`) when you create the database. **Never given to the API.** |
| **App login** `rms_app` (SQL login) | The running API | `db_datareader` + `db_datawriter` on the RMS database only. No `db_owner`, not `sysadmin`, **never `sa`**. |

The runtime account does ordinary reads and writes (including the first-Admin creation and the demo-account
deactivation described in section 7). If a later version adds a feature that needs more (for example a
stored procedure), the release notes must say so.

Create the database and the login (run in SSMS or `sqlcmd` as the migration account). The password comes
from an environment variable in your own session, so it is not typed on a command line (sqlcmd expands
`$(NAME)` from the environment):

```powershell
# 1) Generate a strong password for rms_app (letters and digits only, so it is safe inside SQL and a connection string)
$pw = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ })
$env:RMS_APP_PW = $pw        # lives only in this PowerShell window; store it in the customer's password manager, not here
```

```sql
-- file: create-rms-database.sql  (run with: sqlcmd -S <SERVER> -E -i create-rms-database.sql)
CREATE DATABASE [RMS];
GO
CREATE LOGIN [rms_app] WITH PASSWORD = N'$(RMS_APP_PW)', CHECK_POLICY = ON, DEFAULT_DATABASE = [RMS];
GO
USE [RMS];
CREATE USER [rms_app] FOR LOGIN [rms_app];
ALTER ROLE db_datareader ADD MEMBER [rms_app];
ALTER ROLE db_datawriter ADD MEMBER [rms_app];
GO
```

Then clear the variable: `Remove-Item Env:RMS_APP_PW`. Use `-E` (Windows authentication of the person
installing) or `-U <migration user>` with `SQLCMDPASSWORD` set the same way.

### 4.1 Make the audit log append-only for the application login

The API records who did what in `dbo.AuditLogs` (staff changes, voids, refunds, discounts, shifts, settings
...). It only ever **inserts** into that table. Take away the right to change or remove rows, so that even a
bug or a stolen application password cannot erase the trail. Run once, **after** the schema script has
created the table, as the migration/admin account (replace `<APP_USER>` with the database user of the
application login, `rms_app` in this guide):

```sql
USE [RMS];
DENY UPDATE, DELETE ON OBJECT::dbo.AuditLogs TO [<APP_USER>];
```

An explicit DENY overrides the `db_datawriter` role, so nothing else needs to change. SELECT and INSERT
still work. (The migration account, and the go-live reset script run by an administrator, are not affected.)

**Prove it works.** As an administrator, impersonate the application user and try to change a row. Both
statements must fail with "The UPDATE permission was denied" / "The DELETE permission was denied" (the
`WHERE 1 = 0` means no data could be touched even if it worked), and the SELECT must succeed:

```sql
USE [RMS];
EXECUTE AS USER = N'<APP_USER>';
BEGIN TRY UPDATE dbo.AuditLogs SET Summary = N'x' WHERE 1 = 0; PRINT 'FAIL: update was allowed'; END TRY
BEGIN CATCH PRINT 'OK, update refused: ' + ERROR_MESSAGE(); END CATCH
BEGIN TRY DELETE FROM dbo.AuditLogs WHERE 1 = 0; PRINT 'FAIL: delete was allowed'; END TRY
BEGIN CATCH PRINT 'OK, delete refused: ' + ERROR_MESSAGE(); END CATCH
SELECT TOP (1) AuditLogID FROM dbo.AuditLogs;      -- must still work
REVERT;
```

(Alternative: connect as the application login with `sqlcmd -U <APP_LOGIN>` and run the same statements.)
If either statement prints `FAIL`, stop and fix the permissions before handover. The API itself also refuses
to update or delete an audit row through EF; the DENY is the protection that does not depend on the code.

**Retention:** keep everything; there is no automatic deletion. A busy site writes roughly 1,500 rows a day
(a few hundred KB), well under 250 MB a year. See "Decisions for the business" (B4) in
`DELIVERY_CHECKLIST.md`; the only recommended trim is an annual export to CSV by an administrator.

SQL Server must allow SQL authentication ("mixed mode") for the `rms_app` login; if it is Windows-only, either
switch the instance to mixed mode or run the API service under a Windows account and use
`Integrated Security=SSPI` (then grant that account the same two roles). **(untested)**

## 5. Configuration: environment variables

Set these **on the service** (section 10), not in a file. Names are exact; the double underscore `__` is the
separator. Values are never stored in `appsettings.json`.

| Name | Required? | Example shape (not a real value) |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | **Required** | `Production` |
| `ASPNETCORE_URLS` | **Required** (otherwise the API listens on port 5000) | `http://127.0.0.1:5277` (proxy layout) or `http://0.0.0.0:5277` (two-origin layout) |
| `ConnectionStrings__DefaultConnection` | **Required** | `Server=<HOST>;Database=RMS;User Id=rms_app;Password=<PASSWORD>;Encrypt=True;` (see section 5.2) |
| `Jwt__Key` | **Required** | 48+ random characters (section 5.1). The API refuses to start if it is missing, shorter than 32 bytes, a placeholder, or the known leaked development key. |
| `Jwt__Issuer` | Required (the default `RMS.API` in `appsettings.json` is fine) | `RMS.API` |
| `Jwt__Audience` | Required (default `RMS.Client` is fine) | `RMS.Client` |
| `Bootstrap__AdminUsername` | **Required for the first start** | `owner` (3-50 chars: letters, digits, `.` `_`) |
| `Bootstrap__AdminPassword` | **Required for the first start** | a strong temporary password; the Admin must change it at first sign-in |
| `AllowedHosts` | Strongly recommended (the API logs a warning if empty or `*`) | `rms.<customer>.local` (semicolon-separated for several) |
| `ForwardedHeaders__Enabled` | **Required behind a reverse proxy** (default `false`) | `true` |
| `ForwardedHeaders__KnownProxies__0` | Only if the proxy is on **another machine** (a proxy on the same machine is trusted automatically) | `192.168.1.5` |
| `ForwardedHeaders__KnownNetworks__0` | Alternative to `KnownProxies` | `192.168.1.0/24` |
| `Cors__AllowedOrigins__0`, `__1`, ... | Only in the two-origin layout. **Leave unset in the proxy layout.** | `http://192.168.1.20:3000` (scheme://host[:port], no path, no `*`) |
| `Jwt__ExpiryMinutes` | Optional (default 480) | `480` |
| `Bootstrap__DeactivateDemoAccounts` | Optional (default `true`) | `true` |
| `Limits__MaxRequestBodyBytes` | Optional (default 1048576 = 1 MB). Requests larger than this are refused with 413; raise it only if a real upload needs it. | `1048576` |
| `LoginLockout__Enabled` | Optional (default `true`). Turn off **only** to recover a locked-out sole Admin (section 7.1). | `true` |
| `LoginLockout__Threshold` | Optional (default 5; allowed 3 to 20): failed sign-ins that start a lock | `5` |
| `LoginLockout__WindowMinutes` | Optional (default 10; 1 to 60): the failures must happen within this time | `10` |
| `LoginLockout__BaseLockMinutes` | Optional (default 5; 1 to 60): first lock, doubled for each repeat | `5` |
| `LoginLockout__MaxLockMinutes` | Optional (default 30; not below the base, up to 240): longest lock | `30` |
| `LoginLockout__LockCountResetHours` | Optional (default 24): quiet time after which lock lengths start again | `24` |
| `LoginLockout__CleanupAfterHours` | Optional (default 24): idle counters older than this are deleted | `24` |
| `Restaurant__TimeZoneId` | Optional (default `Asia/Colombo`) | `Asia/Colombo` |
| `Restaurant__BusinessDayStartHour` | Optional (default 0) | `0` |
| `Logging__LogLevel__Default` | Optional (default `Information`) | `Warning` for quieter logs |

If any required value is wrong, the service starts, logs `Invalid configuration: <key names only>` and exits.
The message never contains a value. This also covers a bad `Cors__AllowedOrigins__*` entry and a bad
`LoginLockout__*` value (checked in every environment).

**What each group of settings is for, in one place**

| Group | Rule of thumb |
|---|---|
| `Bootstrap__*` | First start only. After the first Admin has signed in and changed the password, **remove `Bootstrap__AdminPassword`**. `Bootstrap__DeactivateDemoAccounts` stays `true` on a customer system. |
| `ForwardedHeaders__*` | `Enabled=true` whenever a reverse proxy is in front (without it every client looks like one IP, which breaks the per-IP login limit). Add `KnownProxies`/`KnownNetworks` only for a proxy on another machine. Section 11.3. |
| `Cors__AllowedOrigins__*` | Proxy layout: leave unset. Two-origin layout: the exact browser address(es) only (section 12). |
| `Limits__*` | Defaults are right for a restaurant; do not raise `MaxRequestBodyBytes` without a reason. |
| `LoginLockout__*` | Defaults are right; section 7.1 explains the behaviour and the recovery steps. |

### 5.1 Generate a strong `Jwt__Key` (PowerShell)

```powershell
# 48 random bytes as Base64 (64 characters). Copy it straight into the service setting; do not save it in a file or chat.
[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }) -as [byte[]])
```

For stronger randomness use: `$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Fill($b); [Convert]::ToBase64String($b)`.
Generate a **new key per customer**. Changing the key later signs everybody out (they just sign in again).
Never reuse a key from another customer or from a development machine.

### 5.2 Connection string: `Encrypt=True` and a trusted certificate

* Use `Encrypt=True` and **do not** use `TrustServerCertificate=True` in production: it turns off the check
  that you are really talking to your SQL Server, so a person on the network could impersonate it.
* For this to work SQL Server needs a certificate the API machine trusts:
  * SQL Server on the **same machine** as the API: connect with `Server=localhost` (or the machine name)
    and give SQL Server a certificate whose name matches what you type in `Server=` (SQL Server Configuration
    Manager > Protocols > Certificate), issued by a CA that Windows trusts (your internal CA, or a public one).
  * Do **not** point `Server=` at an IP address when the certificate carries a name: use the name.
  * A self-signed certificate works only after you import it into **Trusted Root Certification Authorities**
    on the API machine (`certlm.msc`). That is acceptable; ignoring validation is not.
* Express edition does not use encryption unless a certificate is configured. If you cannot set one up on
  day one, an explicit, documented exception for a SQL Server on the **same machine** (`Server=localhost`,
  shared memory/loopback) is a smaller risk than for a remote server; record it in the handover notes and
  fix it later. **(business/security decision)**

## 6. Create / update the database schema (no EF tools on the customer PC)

**On the dev machine** (needs the EF tools and the source). Run from the solution root:

```powershell
dotnet ef migrations script --idempotent --project RMS.Infrastructure --startup-project RMS.API --output deploy\out\rms-schema.sql
```

* `--idempotent` makes the script safe to run on a database that already has some or all migrations: it checks
  `__EFMigrationsHistory` before each one. Run it for **every release** and ship the file with the release.
* Do **not** set `ASPNETCORE_ENVIRONMENT=Production` on the dev machine for this command: the startup checks
  of the API refuse to run outside Development without real configuration. The default (Development) is correct.
  Generating the script does not connect to a database. **(untested by the author)**
* Read the script before shipping it. Look for `DROP`, `DELETE FROM` and `ALTER ... DROP COLUMN`, and ask
  the developer to explain any you do not expect. The version 1.0.0 script has exactly two, both expected:
  `DROP COLUMN [InvoiceNumber]` on `Payments` (migration 13, the number moved to `Orders`) and
  `DROP TABLE [dbo].[InvoiceCounters]` (migration 16, only after its rows were copied to a new table).
* **Ship `deploy\out\rms-schema.sql`, regenerated for this release (32 migrations; the last is `AddVoidSlipAndSystemAudit`).
  Before applying `AddVoidSlipAndSystemAudit` to an existing database, run the read-only
  `deploy\BATCH7_PRECHECK.sql` and compare with the results listed at its top.
  Before applying `AddSupplierDetails` to a database that already has suppliers, run the read-only
  `deploy\SUPPLIER_PRECHECK.sql`: it must return no rows.
  Before applying `AddReservationFeeSetting` to a database that already has orders, run the read-only
  `deploy\RESERVATION_PRECHECK.sql`: it must return no rows.
  On its first start the API closes yesterday's and today's bookings still "Confirmed" 2 hours after
  their time as No-show (status only). Check in guests who are actually seated before restarting.
  `deploy\migrations.sql` is an OLD copy and is marked SUPERSEDED: never ship it.**
* The script includes the seed data of migration 2: the four demo accounts **with their password hashes** (never the
  passwords). Treat it like any confidential file: carry it on the installer's own media, do not e-mail or post it,
  and remember those accounts are deactivated at first start (section 7).

**On the customer PC**, as the migration account, after taking a backup (section 8 or `RESTORE_GUIDE.md`):

```powershell
sqlcmd -S <SERVER> -d RMS -E -b -I -i C:\RMS\release\rms-schema.sql
```

`-b` makes sqlcmd stop with a non-zero exit code on the first error. `-I` turns on quoted identifiers,
which SQL Server requires for the filtered indexes in this schema (use it for any script run with sqlcmd). Alternative: open the file in SSMS,
select the RMS database, and execute. Afterwards:

```sql
SELECT TOP 5 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC;   -- newest migration is the one you expect
```

**Before applying the `AddAuditLogDetails` migration** (it narrows three `AuditLogs` columns from
`nvarchar(max)`), run this once as the migration account. Nothing in earlier versions ever wrote to the
table, so it should return `0` rows and `NULL` lengths. **If it returns rows, STOP** and ask the developer:

```sql
SELECT COUNT(*) AS [Rows], MAX(LEN(Module)) AS MaxModule, MAX(LEN(ActionType)) AS MaxActionType,
       MAX(LEN(EntityName)) AS MaxEntityName FROM dbo.AuditLogs;
```

Applying the script would fail (and, because it runs in a transaction, change nothing) only if a stored
`Module` is longer than 40, an `ActionType` longer than 60, or an `EntityName` longer than 60 characters.
Re-run the `DENY` of section 4.1 afterwards if the table was ever recreated.

**Never run the API against a database whose schema is older than the API.** Always: stop API, backup, apply
script, start API.

### 6.1 The migrations of version 1.0.0, in order

`SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId` must list all 27 after the script ran, the
last being `20261118042417_AddLoginLockouts`. The script is idempotent, so a database that already has the
first N only gets the rest. Rows marked **CHECK** need the action in the last column before applying.

| # | MigrationId | What it does | Action |
|---|---|---|---|
| 1 | `20260803085424_InitialCreate` | Creates the base tables (menu, tables, customers, staff and roles, orders, payments, kitchen tickets, stock, discounts, audit and login logs). | |
| 2 | `20260803111520_SeedInitialData` | Seeds starting menu items, tables, roles and the four **demo accounts** with known passwords. | Demo accounts are deactivated at first start (section 7). |
| 3 | `20260818040140_AddInventoryItemIsActive` | Adds an "active" flag to stock items; marks one seed menu item unavailable. | |
| 4 | `20260818083954_AddTaxSetting` | Tax settings table; seeds "Default (No Tax)" at 0%. | Set the real tax in Settings before trading. |
| 5 | `20260819034544_AddGrnReversal` | Goods-receipt reversals (tables for reversing a received delivery). | |
| 6 | `20260824060316_AddDailyOrderNumber` | Order numbers restart each business day (adds a daily counter table). | |
| 7 | `20260825051814_AddDailyKOTNumber` | Same for kitchen ticket numbers. | |
| 8 | `20260924082444_AddInvoiceNumberAndReservationFee` | Invoice counter table; reservation fee on reservations and payments. | |
| 9 | `20260924092706_AddDiscountValidityDates` | Renames the discount start and end date columns to validity dates. | |
| 10 | `20260924094044_AddItemLevelDiscount` | Discounts on a single order line. | |
| 11 | `20260924105314_AddCashierShifts` | Cashier shifts and cash in/out movements; payments linked to a shift. | |
| 12 | `20260924111316_AddExpenseManagement` | Expenses and expense categories (seeds the categories). | |
| 13 | `20260928060204_MoveInvoiceNumberToOrder` | Invoice number moves from the payment to the order. **Drops `Payments.InvoiceNumber`.** | Expected; only matters for old test databases. |
| 14 | `20260928061803_AddExpenseSoftDelete` | Expenses are voided (with reason and who), never deleted. | |
| 15 | `20260929060218_AddOrderPaidAtSnapshotAndRefundShift` | Order paid time and frozen billing figures (subtotal, discounts, tax rate and amount, fee); refunds linked to the shift. **Runs an UPDATE** that fills the paid time of existing orders from their payments. | |
| 16 | `20260929104741_FixInvoiceCounterIdentity` | Rebuilds the invoice counter table so its year is a plain key (copies the rows, then drops the old table). | Expected. |
| 17 | `20260930050050_AddStorekeeperRole` | Adds the Storekeeper role. | |
| 18 | `20261001060743_AddOrderCancellation` | Cancelled orders keep time, who and reason. | |
| 19 | `20261001061418_AddShiftAndUniquenessConstraints` | Unique rules: one active tax setting, **one customer per phone number**, **one open shift per cashier**; who closed a shift. | **CHECK** on a database with real data: duplicate phones or two open shifts make the script fail (and roll back). Run `CUSTOMER_PHONE_CHECK.sql` from the source repo root first. |
| 20 | `20261028035232_RestrictHistoryDeletes` | Foreign keys changed so history cannot be wiped by deleting a menu item, table or customer. | |
| 21 | `20261111063424_AddShiftDifferenceReason` | Reason recorded when a shift's counted cash differs. | |
| 22 | `20261113042601_AddRestaurantSettings` | One settings row: restaurant name, kitchen mode (Display or PrintOnly), auto-print, receipt and KOT format. Seeds defaults. | Set in Admin > Settings. |
| 23 | `20261116092007_AddStaffManagement` | Staff created date, "must change password" flag, password-changed time (old tokens stop working after a reset). | |
| 24 | `20261117044034_AddOrderTaxName` | Tax name stored on each order (frozen with the rate). Open orders without it can be filled with `TAX_SNAPSHOT_BACKFILL.sql` (optional, repo root, preview-only). | |
| 25 | `20261117084346_AddAuditLogDetails` | Audit log: who, role, IP, summary, details, correlation; narrows three columns; five indexes. | **CHECK** the `AuditLogs` pre-check below. Then apply the `DENY` (4.1). |
| 26 | `20261118040625_AddReportIndexes` | Five indexes that make date-range reports fast (`Payments.PaymentDate`, `Refunds.RefundDate`, `Orders.PaidAt`, `OrderDiscounts.AppliedAt`, `OrderItems.VoidedAt`). | See the note below. |
| 27 | `20261118042417_AddLoginLockouts` | Table `LoginLockouts`: failed sign-in counters and temporary locks per username (no passwords). | Section 7.1. |

**Report indexes (migration 26), the write-heavy note.** `Payments`, `Refunds`, `Orders`, `OrderDiscounts` and
`OrderItems` are the tables written on every sale, so each new index adds a small cost to every insert/update
(unnoticeable at restaurant volumes; do not add more). Building them takes a short time and **blocks writes to
that table while it runs** (SQL Server Express has no online index build), a few seconds on a small database and
up to a minute or so on years of history. Apply the script **outside service hours**, as the update procedure
(section 14) already says. They are what keeps the weekly, monthly and yearly reports fast: do not drop them.

## 7. First start: the Admin account and the demo accounts

The database schema script seeds four **demo accounts** (`admin`, `cashier`, `waiter`, `kitchen`) with
known passwords, for development. On a customer system they must not stay active.

1. Set `Bootstrap__AdminUsername` and `Bootstrap__AdminPassword` on the service (section 5), then start it.
2. At startup (outside Development) the API: creates that Admin if no real (non-demo) active Admin exists;
   the account is flagged **must change password**; **only then** deactivates the four demo accounts
   (never if that would leave no active Admin). It logs the actions without passwords.
3. Sign in once as that Admin, choose a new password, then **remove `Bootstrap__AdminPassword` from the
   service** (keep or remove the username as you wish) and restart.
4. **Verify** the demo accounts are inactive:

```sql
SELECT StaffID, Username, IsActive FROM Staff WHERE StaffID <= 4 ORDER BY StaffID;   -- IsActive must be 0 for all four
```

   and try to sign in as `admin` with the old demo password: it must fail with the normal wrong-password message.
5. Create the real staff (Admin > Staff). Leaving `Bootstrap__DeactivateDemoAccounts=false` keeps demo
   accounts alive and is **only** for development.

Known limitation to tell the customer: the demo password hashes still exist in the database history and in
the source repository's history; deactivation (not deletion) is what protects the system.

### 7.1 Sign-in lockout (password guessing against one account)

Besides the per-IP limit (5 sign-in requests a minute per address), each **username** is locked for a while
after repeated failures, whichever addresses the attempts come from. It applies to unknown usernames too, so an
attacker cannot tell which usernames exist. The table is `LoginLockouts` (created by the schema script; it holds
no passwords). Defaults, all optional environment variables (section 5):

| Setting | Default | Meaning |
|---|---|---|
| `LoginLockout__Enabled` | `true` | Master switch. |
| `LoginLockout__Threshold` | `5` | Failures that start a lock (3 to 20). |
| `LoginLockout__WindowMinutes` | `10` | ... within this many minutes (1 to 60). |
| `LoginLockout__BaseLockMinutes` | `5` | First lock; doubles for each repeated lock: 5, 10, 20, then the cap (1 to 60). |
| `LoginLockout__MaxLockMinutes` | `30` | Longest lock (not below the base; up to 240). |
| `LoginLockout__LockCountResetHours` | `24` | Quiet time after which the lock length starts again at the base. |
| `LoginLockout__CleanupAfterHours` | `24` | Idle counters older than this are deleted. |

A bad value stops the API at startup with a message naming the setting. While locked, every attempt (even with
the right password) answers HTTP 429 `LOGIN_TEMPORARILY_LOCKED` with `retryAfterSeconds`, and the lock is not
extended by further attempts. A successful sign-in, a password reset, reactivating the account or an Admin unlock
ends it. The audit log gets one `ACCOUNT_LOCKED` row per lock and `ACCOUNT_UNLOCKED` when an Admin unlocks.

**Unlocking**
1. An Admin: **POST `/api/staff/{id}/unlock`** (the staff list shows `lockedUntil` while locked).
2. Or wait: at most `MaxLockMinutes` (30 by default).
3. **The only Admin is locked out (break-glass).** Either wait, or run this once in SQL Server (it removes only
   the counter, nothing else):

```sql
DELETE FROM dbo.LoginLockouts WHERE UsernameKey = N'<admin username in lower case>';
```

   or set `LoginLockout__Enabled=false` on the service, restart, sign in, then **set it back to `true`** and
   restart (the API logs a warning at startup while it is off).

Honest limit: someone who can reach the sign-in page can keep a *known* username locked by sending a few wrong
passwords every half hour. The caps, the unlock endpoint, the audit rows and the per-IP limit keep this from
being serious; the real fix is to keep the sign-in page on the restaurant network only (section 9).

## 8. Backups (the customer's data is only as safe as its last tested restore)

Scripts: `deploy\backup-database.ps1` (backup, verify, retention, optional second copy) and
`deploy\register-backup-task.ps1` (daily task). SQL Express has no SQL Agent, hence the Windows Scheduled Task.

Permissions for the backup identity (the task runs as `SYSTEM` by default, which uses Windows authentication):

```sql
-- as the migration/admin account
CREATE LOGIN [NT AUTHORITY\SYSTEM] FROM WINDOWS;           -- may already exist
USE [RMS]; CREATE USER [NT AUTHORITY\SYSTEM] FOR LOGIN [NT AUTHORITY\SYSTEM];
ALTER ROLE db_backupoperator ADD MEMBER [NT AUTHORITY\SYSTEM];
```

Then (elevated PowerShell, adjust names):

```powershell
.\register-backup-task.ps1 -Server "localhost" -Database RMS -BackupFolder D:\RMSBackups -CopyToFolder E:\RMSBackups -Time 02:30 -RetentionDays 14
Start-ScheduledTask -TaskName "RMS Database Backup"      # run once now, then read D:\RMSBackups\backup.log
```

* The backup folder is written by the **SQL Server service account**: give it Modify rights on that folder.
* **A backup on the same disk as the database is not a backup.** Disk failure, ransomware or theft takes both.
  Point `-CopyToFolder` at a **different device**: an external USB drive that is kept plugged in (and rotated
  weekly to a second drive taken home), a cloud-synced folder (OneDrive/Google Drive/Dropbox desktop client;
  consider encrypting, because the file contains staff, customer and sales data), or a share on another
  PC. If a person must swap drives, name that person in the handover. **(business decision: who owns the
  backups, how long to keep them, whether cloud storage is allowed)**
* Compression: the script tries compression and, on SQL Server's specific "not supported" error, repeats
  without it and logs a note.
* **A backup that has never been restored is a hope.** Do the test restore in `RESTORE_GUIDE.md` before
  handover and every few months.
* Using a SQL login for backups instead: create it with `db_backupoperator`, set `RMS_BACKUP_USER` /
  `RMS_BACKUP_PASSWORD` as machine environment variables (readable by local administrators), and pass
  `-SqlUserEnvVar RMS_BACKUP_USER -SqlPasswordEnvVar RMS_BACKUP_PASSWORD`.

## 9. Firewall and ports

| Layout | Open inbound | Keep closed |
|---|---|---|
| Proxy (recommended) | **443** (and **80** only to redirect to 443) | **5277** and **3000** (they listen on `127.0.0.1` anyway), **1433** unless SQL Server is on another machine |
| Two-origin | **3000** (frontend), **5277** (API) | 1433 |
| SQL Server on a separate machine | On the **SQL machine**: **1433/TCP** from the API machine's IP only | everything else |

```powershell
New-NetFirewallRule -DisplayName "RMS HTTPS" -Direction Inbound -Protocol TCP -LocalPort 443 -Action Allow -Profile Domain,Private
# SQL on another machine (run on the SQL machine); replace the address with the API machine's fixed IP:
New-NetFirewallRule -DisplayName "RMS SQL from API" -Direction Inbound -Protocol TCP -LocalPort 1433 -RemoteAddress 192.168.1.10 -Action Allow
```

Never forward any of these ports from the router to the internet unless the customer has agreed and a
security review has been done.

## 10. Run the API as a Windows service

### 10.1 With NSSM (main path)

Download NSSM (nssm.cc), put `nssm.exe` somewhere permanent (for example `C:\RMS\tools`). Elevated Command Prompt:

```
mkdir C:\RMS\api\logs
nssm install RMS-API "C:\Program Files\dotnet\dotnet.exe" "C:\RMS\api\RMS.API.dll"
nssm set RMS-API AppDirectory "C:\RMS\api"
nssm set RMS-API DisplayName "RMS API"
nssm set RMS-API Start SERVICE_AUTO_START
nssm set RMS-API AppStdout "C:\RMS\api\logs\out.log"
nssm set RMS-API AppStderr "C:\RMS\api\logs\error.log"
nssm set RMS-API AppRotateFiles 1
nssm set RMS-API AppRotateOnline 1
nssm set RMS-API AppRotateBytes 10485760
nssm set RMS-API AppExit Default Restart
nssm set RMS-API AppRestartDelay 5000
```

**Environment variables, set through the service manager, not a file.** Use the NSSM window so secrets are
not typed on a command line or kept in shell history:

```
nssm edit RMS-API         →  tab "Environment"  →  one NAME=value per line  →  Edit service
```

Paste, one per line (placeholders; use your own values):

```
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:5277
ConnectionStrings__DefaultConnection=<see section 5>
Jwt__Key=<generated key>
Jwt__Issuer=RMS.API
Jwt__Audience=RMS.Client
AllowedHosts=rms.<customer>.local
ForwardedHeaders__Enabled=true
Bootstrap__AdminUsername=<first admin name>
Bootstrap__AdminPassword=<temporary password>
```

(A scripted alternative, `nssm set RMS-API AppEnvironmentExtra NAME=value NAME2=value2 ...`, replaces the whole
list and puts values on a command line that other administrators can see for a moment. Prefer the window.)

Then: `nssm start RMS-API`, and check `curl http://127.0.0.1:5277/health` (section 13).

Service account: the default (LocalSystem) works. A less powerful account is better: set
`nssm set RMS-API ObjectName "NT AUTHORITY\LocalService"` and give that account **Read** on `C:\RMS\api`
and **Modify** on `C:\RMS\api\logs`. **(untested)**

Useful: `nssm status RMS-API`, `nssm restart RMS-API`, `nssm stop RMS-API`, `nssm remove RMS-API confirm`.

> **Where the values are stored, and who can read them.** NSSM keeps the environment in the **Windows
> registry** (`HKLM\SYSTEM\CurrentControlSet\Services\RMS-API\Parameters\AppEnvironmentExtra`). Anyone who is
> a **local administrator** on that PC can read it, so the key and the database password are exposed to every
> local admin (and anyone who gets admin). **Restrict who has administrator rights on the PC** (staff and
> the restaurant's daily-use accounts must be standard users; use one named admin account for support) and
> keep a record of who holds it. On a default Windows install the `Services` registry key can also be readable
> by ordinary users; to be sure, check `(Get-Acl "HKLM:\SYSTEM\CurrentControlSet\Services\RMS-API").Access`
> and remove read access for `BUILTIN\Users` and `Authenticated Users` (regedit > right-click the key >
> Permissions; disable inheritance, keep SYSTEM and Administrators). **(untested: confirm on the customer's Windows version)**

### 10.2 With WinSW (alternative)

WinSW's XML file would put secrets in a plain-text file, so keep **secrets out of the XML**. Put only
non-secret settings in the XML and put the secrets in the service's own environment in the registry
(Windows reads a `REG_MULTI_SZ` value named `Environment` under the service key for any service):

```xml
<!-- C:\RMS\api\rms-api-service.xml  (rename WinSW-x64.exe to rms-api-service.exe next to it) -->
<service>
  <id>RMS-API</id>
  <name>RMS API</name>
  <executable>C:\Program Files\dotnet\dotnet.exe</executable>
  <arguments>C:\RMS\api\RMS.API.dll</arguments>
  <workingdirectory>C:\RMS\api</workingdirectory>
  <env name="ASPNETCORE_ENVIRONMENT" value="Production" />
  <env name="ASPNETCORE_URLS" value="http://127.0.0.1:5277" />
  <env name="ForwardedHeaders__Enabled" value="true" />
  <startmode>Automatic</startmode>
  <onfailure action="restart" delay="5 sec" />
  <log mode="roll" />
</service>
```

```
rms-api-service.exe install
```

Then add the secrets in `regedit` at `HKLM\SYSTEM\CurrentControlSet\Services\RMS-API`: new **Multi-String Value**
named `Environment`, one `NAME=value` per line (`ConnectionStrings__DefaultConnection`, `Jwt__Key`,
`Bootstrap__AdminUsername`, ...). Then `rms-api-service.exe start`. **(untested: the interaction between WinSW's own
`<env>` entries and a registry `Environment` value should be confirmed on first use)**. The same warning
about local administrators applies.

## 11. HTTPS and the reverse proxy

TLS terminates at the proxy. Get a certificate the **tablets and tills trust**:

* If the customer has a public domain name: a normal public certificate (Let's Encrypt via win-acme works on IIS)
  and a DNS name that resolves to the server's LAN address.
* Otherwise: create a small internal CA (or use a tool such as `mkcert`) and issue a certificate whose
  **Subject Alternative Name contains the exact name the tablets will type** (and the fixed IP, if people use
  it). Import the CA certificate into every device's trust store (Windows: Trusted Root Certification
  Authorities; Android/iOS: install the CA certificate profile). A certificate that browsers only click through
  as "not secure" breaks WebSockets and the QZ Tray secure connection.
* Expiry: note the expiry date in the handover; an expired certificate stops all tablets at once.

### 11.1 IIS (URL Rewrite + ARR)

1. Install **URL Rewrite**, **Application Request Routing**, and the Windows feature **WebSocket Protocol**.
2. IIS Manager > server > *Application Request Routing Cache* > *Server Proxy Settings* > tick **Enable proxy**.
3. Create a site (empty folder, for example `C:\RMS\proxy`) bound to **https :443** with the certificate and the
   host name. Add this `web.config` in that folder:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <system.webServer>
    <rewrite>
      <rules>
        <rule name="API" stopProcessing="true">
          <match url="^api/(.*)" />
          <action type="Rewrite" url="http://127.0.0.1:5277/api/{R:1}" />
          <serverVariables>
            <set name="HTTP_X_FORWARDED_PROTO" value="https" />
          </serverVariables>
        </rule>
        <rule name="Hubs" stopProcessing="true">
          <match url="^hubs/(.*)" />
          <action type="Rewrite" url="http://127.0.0.1:5277/hubs/{R:1}" />
          <serverVariables>
            <set name="HTTP_X_FORWARDED_PROTO" value="https" />
          </serverVariables>
        </rule>
        <rule name="Frontend" stopProcessing="true">
          <match url=".*" />
          <action type="Rewrite" url="http://127.0.0.1:3000/{R:0}" />
        </rule>
      </rules>
    </rewrite>
  </system.webServer>
</configuration>
```

4. IIS refuses to set `HTTP_X_FORWARDED_PROTO` until it is allowed: IIS Manager > the site > *URL Rewrite* >
   *View Server Variables* > **Add** `HTTP_X_FORWARDED_PROTO`. ARR already adds `X-Forwarded-For`.
5. **Do not log query strings.** SignalR connections send the access token in the query string of
   `/hubs/...`, so a normal access log would store valid tokens. IIS logs fields per site, not per path:
   IIS Manager > the proxy site > *Logging* > *Select Fields* > **untick `URI Query` (cs-uri-query)**.
   Also keep Failed Request Tracing off, and do not enable ARR "trace".
6. ARR defaults buffer responses; long-lived WebSocket connections are fine, but set *Server Proxy Settings >
   Time-out* to at least 120 seconds. **(untested)**

### 11.2 nginx (alternative)

```nginx
server {
    listen 443 ssl;
    server_name rms.<customer>.local;
    ssl_certificate     C:/RMS/tls/rms.crt;
    ssl_certificate_key C:/RMS/tls/rms.key;     # restrict who can read this file

    # Log WITHOUT query strings: $uri has none; $request_uri and $request do.
    log_format rms '$remote_addr [$time_local] "$request_method $uri" $status $body_bytes_sent';
    access_log logs/access.log rms;

    location /hubs/ {
        proxy_pass http://127.0.0.1:5277;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto https;
        proxy_read_timeout 3600s;
        proxy_buffering off;
    }
    location /api/ {
        proxy_pass http://127.0.0.1:5277;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto https;
    }
    location / {
        proxy_pass http://127.0.0.1:3000;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto https;
    }
}
server { listen 80; server_name rms.<customer>.local; return 301 https://$host$request_uri; }
```

(The port-80 redirect uses `$request_uri`; it never carries hub tokens because hubs are only used over 443.)

### 11.3 ForwardedHeaders behind the proxy

Set `ForwardedHeaders__Enabled=true`. A proxy on the **same machine** is trusted automatically (loopback).
If the proxy is another machine, also set `ForwardedHeaders__KnownProxies__0=<proxy IP>` (or
`ForwardedHeaders__KnownNetworks__0=<CIDR>`). Without this, the API sees every request coming from
`127.0.0.1`, so **all users share one login rate-limit bucket** (one person typing wrong passwords can
lock out the whole restaurant) and HTTPS redirect/HSTS behave wrongly. The API trusts only **one** hop.

### 11.4 Kestrel with its own certificate (alternative, not recommended with this frontend)

The API can serve HTTPS itself, for example with the certificate in the machine store (no password in config):

```
ASPNETCORE_URLS=            (leave unset: Kestrel__Endpoints takes over)
Kestrel__Endpoints__Https__Url=https://0.0.0.0:5001
Kestrel__Endpoints__Https__Certificate__Subject=rms.<customer>.local
Kestrel__Endpoints__Https__Certificate__Store=My
Kestrel__Endpoints__Https__Certificate__Location=LocalMachine
```

The service account needs permission on the certificate's private key. The catch: the Node frontend serves
plain `http`, and a page loaded over `http` can call an `https` API but then the two origins need CORS, and
if you ever serve the page over `https`, the API must be https too. With two separate TLS endpoints the
certificate management doubles. Use the proxy layout unless you have a reason not to. **(untested)**

## 12. Alternative: two origins (no proxy)

```
Tablet → http://192.168.1.20:3000   (frontend)  → browser calls → http://192.168.1.10:5277  (API)
```

* API: `ASPNETCORE_URLS=http://0.0.0.0:5277`, `Cors__AllowedOrigins__0=http://192.168.1.20:3000`.
* Frontend: `RMS_API_URL=http://192.168.1.10:5277` (see `INSTALL_FRONTEND.md`, section 3).
* Firewall: open 3000 and 5277 on the LAN.
* **Downside:** everything, including passwords and tokens, crosses the LAN in clear text. It is acceptable only
  on a trusted wired LAN the customer controls. It cannot be mixed with an `https` page (mixed content).

## 13. Tablets and tills on the LAN

* **Fixed address and name.** Give the server a DHCP reservation or a static IP, and a name that every
  device can resolve (router "local DNS"/host override, or an A record on the Windows Server DNS). Tablets
  use the **name**, never a raw IP, so the certificate matches and a later IP change costs nothing.
* **Firewall:** section 9; tablets only ever need 443 on the server.
* **Certificate:** each tablet must trust the issuing CA (section 11), or the page and its WebSockets fail.
  Test from the actual tablet model and browser, including a kitchen display.
* **QZ Tray:** it runs on each till/kitchen PC that prints. When the app is opened over `https`, QZ Tray's secure
  websocket also needs a certificate the **browser** trusts (see `INSTALL_FRONTEND.md`, section 7);
  QZ prints a one-time "untrusted website" prompt unless the QZ signing certificate has been purchased and
  configured. **(business decision: see "Decisions for the business" in `DELIVERY_CHECKLIST.md`)** Tablets without QZ Tray cannot print
  directly: decide which devices print.
* **Time zone and clock:** the API calculates business days in `Restaurant__TimeZoneId` (default `Asia/Colombo`,
  UTC+05:30, no daylight saving). Set the server's Windows time zone to Sri Lanka Standard Time and enable
  time sync (`w32tm /query /status`). Tablets show times in their own time zone setting: check each one.
* **Screen wake:** tablets that go to sleep drop their live connection and miss kitchen tickets. Set the
  display timeout to "never" while charging (Android: Developer options > Stay awake; or the vendor's
  kiosk app), iPad: Settings > Display > Auto-Lock > Never, plus Guided Access for kiosk use. Keep them on
  chargers. Disable battery-saver for the browser. **(untested on the customer's devices)**

## 14. Updating to a new version, and rolling back

**Update** (plan 15 minutes, outside service hours):

1. Tell staff; close open shifts if the release notes say so.
2. **Back up now:** `Start-ScheduledTask -TaskName "RMS Database Backup"`, then confirm in `backup.log` (look at the
   time) and copy the newest file somewhere safe.
3. `nssm stop RMS-API` (and the frontend service, if it is also being updated).
4. Rename `C:\RMS\api` to `C:\RMS\api-old`; copy the new publish folder to `C:\RMS\api`; recreate `logs`.
   (Service settings live in the service manager, so nothing needs re-entering. Do not copy a development
   `appsettings.Development.json`.)
5. Apply the new `rms-schema.sql` (section 6; idempotent; **not** the old `migrations.sql`). Check that the newest
   `MigrationId` is the one in the release notes.
6. `nssm start RMS-API`, check `/health`, sign in, check the version (`RMS.API.dll` > Details) and run `SMOKE_TEST.md`
   (a short run after an update: sections 2, 4, 5 and 8 are enough unless the release notes say otherwise).

**Roll back the application only** (the release failed before it wrote anything and the schema did not change):
stop, rename `api` to `api-failed`, rename `api-old` back to `api`, start.

**Roll back after a schema change:** migrations only move forward. An older API against a newer schema may
fail or may silently misbehave. Do not do it. Restore the **pre-update backup** instead (`RESTORE_GUIDE.md`):
this **loses every order taken since that backup**, so it is the last resort, and it is why step 2 is mandatory
and must be fresh. Prefer fixing forward with a patched release.

## 15. Troubleshooting with `/health`

`GET /health` is anonymous and answers only status, no details. On the server:

```powershell
Invoke-WebRequest http://127.0.0.1:5277/health -UseBasicParsing | Select-Object StatusCode, Content
```

| Answer | Meaning | Do this |
|---|---|---|
| `200 {"status":"ok","database":"up"}` | API and database fine | If users still fail: proxy, certificate or frontend `/config.js` (`INSTALL_FRONTEND.md`, section 10). |
| `503 {"status":"degraded","database":"down"}` | API runs, cannot reach SQL Server | SQL Server service running? Connection string right (name, login, password)? SQL browser/port 1433/firewall? Is the SQL **certificate trusted** (with `Encrypt=True`)? Did the `rms_app` password change? |
| `429 ... TOO_MANY_REQUESTS` | More than 30 health calls a minute from one address | A monitor is polling too fast: slow it down. |
| No answer / connection refused | Service stopped or crashed at startup | `nssm status RMS-API`; read `C:\RMS\api\logs\error.log` and `out.log`: a line starting `Invalid configuration:` names the settings to fix (key names only). Is port 5277 already used (`netstat -ano | findstr :5277`)? |
| Works on the server, not on tablets | Proxy / DNS / firewall / certificate | Open `https://<name>/config.js` from a tablet; check certificate trust, DNS name, firewall 443. |
| Login always "Too many attempts" (code `TOO_MANY_ATTEMPTS`) | Everyone shares one per-IP rate-limit bucket | `ForwardedHeaders__Enabled=true` missing (section 11.3). |
| Sign-in answers 429 `LOGIN_TEMPORARILY_LOCKED` for **one** username | That username had too many failed attempts (it is not the per-IP limit) | Wait the `retryAfterSeconds`, or an Admin: `POST /api/staff/{id}/unlock` (Staff screen > Unlock). Only Admin locked: section 7.1 break-glass. |
| API refuses to start, message names a `LoginLockout:` setting | A bad value (not a number, out of range, max below base) | Fix or remove that `LoginLockout__*` variable (section 5). |
| Reports are slow on a long history | The report indexes are missing | Check migration `20261118040625_AddReportIndexes` is in `__EFMigrationsHistory`. |
| Audit log entries missing for an action | The action is not audited (see `RELEASE_NOTES.md`), or the service logged `AUDIT EVENT NOT RECORDED` | Search the API log for that phrase; it means no signed-in user was attached to the call. |
| Logged out / "session expired" for everyone | `Jwt__Key` changed, or an Admin reset passwords | Expected after a key change; sign in again. |
| Staff bootstrap warning in the log | Migrations not applied | Apply the schema script (section 6) and restart. |
| Add staff says "That role is not valid" | The `Roles` table is missing a row (or a name differs). Check with `SELECT RoleID, RoleName, LEN(RoleName) AS Len FROM Roles ORDER BY RoleID;`: expect five rows, 1 Admin (5), 2 Cashier (7), 3 Waiter (6), 4 Kitchen Staff (13), 5 Storekeeper (11) | Ask the developer; do not guess. **Rule: never delete rows from `Roles` or `Staff` on a live database.** The foreign keys are ON DELETE CASCADE: deleting a role silently deletes every staff member holding it. Deactivate staff in the Staff screen instead. |

Run `deploy\preflight-check.ps1` for a one-page pass/fail summary. Where the logs are: `C:\RMS\api\logs\` (API),
`C:\RMS\frontend\logs\` (frontend), `D:\RMSBackups\backup.log` (backups), proxy logs per section 11.
The API writes no request bodies or query strings to its logs.

## 16. What could not be tested by the author

All scripts and commands in this guide; the exact EF script command on this solution; NSSM/WinSW behaviour on
the customer's Windows version; IIS/ARR and nginx rule sets; SQL certificates and `Encrypt=True`; QZ Tray
over https; tablet sleep behaviour. Also not run against a live database by the author: the audit log writes and the
`DENY` check, the sign-in lockout, the report queries and their new indexes, and the schema script itself (it was
generated, not executed). The repo has 60 automated tests (`dotnet test RMS.slnx`; billing, tax snapshots, passwords, lockout, staff-access cache, reports); the rest, including payments and refunds, rests on code
review. Rehearse on a staging PC with `SMOKE_TEST.md` and correct this guide where reality differs.

## Server-side printing (no browser page needed)

With **Settings > Print from server** on, the API itself prints kitchen tickets, cancellation slips and
receipts. It is **off** by default; while it is off, browsers print through QZ Tray as before.

### Requirements

* The API runs on Windows.
* The USB thermal printers are plugged into **the API PC**.
* Each printer is installed **for all users** (a local printer), not for one signed-in account. The API
  service (section 10) cannot see printers that were added only for a person's own Windows account.
* 80 mm or 58 mm thermal printers that understand ESC/POS. A4 and PDF/XPS printers are not supported.
* Text is printed as plain ASCII, as with QZ Tray: other scripts print as "?".

### Setting it up

1. Install each printer on the API PC and print a Windows test page.
2. Check it is a local printer: in PowerShell, `Get-Printer | Format-Table Name, Type, PortName` should
   show `Local` for it.
3. Apply the database migration `AddServerPrinting` (section 6) with the API stopped, then start the API
   and deploy the matching frontend.
4. Reload every open browser tab. A tab running an older frontend would still print by itself.
5. In the app: **Settings > Server printers**, choose Kitchen, Bar and Receipt printers, press
   **Test print** for each, save, then turn **Print from server** on and save.

### Printers on another PC (not supported out of the box)

A shared printer (`\\HOST\Name`) is **not** visible to the service in the default setup: connections to a
shared printer belong to one Windows user, and `LocalSystem` / `LocalService` normally cannot sign in to
another PC's share. If you must use one, the API service has to run as a dedicated local Windows account
that exists with the same password on both PCs and has the shared printer added for itself. Set that
account and password in **services.msc > RMS-API > Log On**, never with `nssm set ... ObjectName` and a
password on a command line. **(untested)** Plugging the printers into the API PC avoids all of this.

### How jobs behave

* One job at a time per printer, oldest first.
* A job Windows did not accept is retried after 5 s, 30 s and 2 min, then marked **Failed**. A retrying job
  holds back later jobs for that printer so that they stay in order.
* **Sent to printer** means Windows accepted the document, not that paper came out. A printer that is off
  can keep it in the Windows queue and print it later.
* A job that may already be on paper (API stopped while printing, or an error part way) is never sent
  again by itself. Check the printer, then press **Retry** in Print Station.
* Jobs older than 30 minutes are not printed automatically. Finished jobs are deleted after 30 days.
* Failures are shown on the Cashier and Kitchen screens and in Print Station. The API log records the job
  number, the printer and the Windows error, never the ticket or receipt contents.
* The app sends no cash-drawer command.
