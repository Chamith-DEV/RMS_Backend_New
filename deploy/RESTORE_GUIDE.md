# Restoring the RMS database

Companion to `INSTALL_BACKEND.md` (section 8). Script: `deploy\restore-database.ps1`.
**This folder is not committed to git. Nothing here has been run by the author: rehearse on a staging PC.**

## The rules

1. **The API must be stopped during a restore or a swap** (`nssm stop RMS-API`). If it is running, it holds
   connections and can write new orders into a database you are about to replace. The script refuses to swap
   while the service is running.
2. **Never restore over the live database.** First restore to a **new name**, check it, and only then swap.
   The live data is never deleted by these scripts; the old database is kept under a new name.
3. Every restore loses everything entered **after** the backup was taken. Say so to the owner before you start.
4. Work on a copy of the backup file, not the only copy.

## A. Practice / verification restore (safe at any time, live system untouched)

This is also the **test restore** required before handover and every few months.

```powershell
cd C:\RMS\deploy
# 1. What would happen? Read-only inspection, nothing is restored.
.\restore-database.ps1 -Server "localhost" -BackupFile D:\RMSBackups\RMS_20261120_023000.bak -TargetDatabase RMS_verify -DryRun

# 2. Do it. It asks you to type the new database name, restores, runs DBCC CHECKDB and prints row counts.
.\restore-database.ps1 -Server "localhost" -BackupFile D:\RMSBackups\RMS_20261120_023000.bak -TargetDatabase RMS_verify
```

The script refuses if `RMS_verify` already exists, verifies the file (`RESTORE VERIFYONLY ... CHECKSUM`) and
fails if `DBCC CHECKDB` reports a problem. Then look at the data yourself:

* The row counts and the "newest order" date look like the restaurant's real data and the date you expect.
* In SSMS: `SELECT TOP 20 * FROM RMS_verify.dbo.Orders ORDER BY OrderDateTime DESC;`
* **Roles check:** `SELECT RoleID, RoleName, LEN(RoleName) AS Len FROM RMS_verify.dbo.Roles ORDER BY RoleID;` must show exactly five rows: 1 Admin (5), 2 Cashier (7), 3 Waiter (6), 4 Kitchen Staff (13), 5 Storekeeper (11). If a row is missing, ask the developer; do not guess a fix.

To finish the practice run: `DROP DATABASE [RMS_verify];` in SSMS (only after you are sure it is the copy).
Practice restores must use a **different** name; never `RMS`.

## B. Real restore: put the restored copy into service

Use this when the live database is lost, corrupted or wrongly changed.

1. Tell staff the system is down. **Stop the API:** `nssm stop RMS-API` and confirm `nssm status RMS-API` says
   `SERVICE_STOPPED`. (The frontend may stay up; it will show "cannot reach the server".)
2. Do section A with the backup you chose, so `RMS_verify` exists and has been checked.
3. Dry-run the swap:

```powershell
.\restore-database.ps1 -Server "localhost" -Swap -LiveDatabase RMS -VerifiedDatabase RMS_verify `
    -ApiServiceName RMS-API -SafetyBackupFolder D:\RMSBackups\before-swap -DryRun
```

4. Run it without `-DryRun`. You are asked to **type the live database name**. The script then: takes and verifies a
   **safety backup of the current live database** (so the swap itself can be undone), sets the live database to
   single-user, renames `RMS` to `RMS_old_<time>`, renames `RMS_verify` to `RMS`, and restores multi-user access.
5. `nssm start RMS-API`, then `Invoke-WebRequest http://127.0.0.1:5277/health -UseBasicParsing` must show
   `database: up`. Sign in as an Admin and look at today's orders. Run the **Roles check** on the live database
   (`SELECT RoleID, RoleName, LEN(RoleName) AS Len FROM Roles ORDER BY RoleID;`: five rows, 1 Admin (5), 2 Cashier (7),
   3 Waiter (6), 4 Kitchen Staff (13), 5 Storekeeper (11)); if a row is missing, ask the developer.
6. Tell the owner exactly which time the data goes back to.
7. Keep `RMS_old_<time>` for at least a week, then drop it in SSMS (`DROP DATABASE [RMS_old_<time>];`). The old
   database's files stay on disk until it is dropped; check free disk space.

**If a step fails** the script stops and prints the safety-backup path. Do not improvise: list the databases in
SSMS (`SELECT name, state_desc FROM sys.databases`), work out which step completed, and finish or reverse
the renames by hand (`ALTER DATABASE ... MODIFY NAME = ...`). A rename is instant and reversible.

Notes:
* The restored database carries its own users. On the **same server** the `rms_app` login maps automatically. On a
  **different server**, create the login first and re-link: `ALTER USER [rms_app] WITH LOGIN = [rms_app];` in that
  database (an "orphaned user" otherwise causes `/health` 503 / login failures).
* Renaming a database does not rename its files on disk (they keep the `_verify` name). That is harmless.
* If the schema in the backup is **older** than the API you are running, apply the current `rms-schema.sql`
  (idempotent) **before** starting the API. If it is **newer**, install the matching API version.
* Staff sessions: after a restore old tokens still validate (same `Jwt__Key`), but changes made after the
  backup (a password change, a deactivated user) are rolled back too: re-check the staff list.
* SSMS fallback: right-click Databases > Restore Database > Device; choose a **new** database name and tick
  *Verify backup media*; on Options tick *Relocate all files*. Same rules apply.

## C. Off-machine copies (a backup on the same disk is not a backup)

`backup-database.ps1 -CopyToFolder <path>` copies every verified backup to a second place, and fails the run if
the copy is incomplete. The second place must survive the loss of this PC:

| Option | Notes |
|---|---|
| External USB drive, always plugged in | Cheapest. Two drives rotated weekly (one off-site, e.g. at the owner's home) protect against fire, theft and ransomware that reaches a plugged-in drive. A named person must swap them. |
| Cloud-synced folder (OneDrive, Google Drive, Dropbox desktop client) | Automatic and off-site. The file contains staff, customer and sales data: agree this with the owner, use a business account, and consider enabling the provider's encryption/versioning. Check the sync client is signed in (a signed-out client silently stops). |
| Share on another PC or NAS | Good if that machine is in another room and not always logged in with the same credentials. |
| Manual copy | Better than nothing, but it depends on a person remembering. |

Decide **who owns the backups**, **how many days/weeks are kept**, and **who checks `backup.log` weekly** and
record it in `DELIVERY_CHECKLIST.md`. These are business decisions. Do a **test restore from the off-machine copy**
(not from the original disk) before handover: that proves the copy is usable.
