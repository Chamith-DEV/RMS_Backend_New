<#
.SYNOPSIS
  Safe two-step restore: (1) restore a backup into a NEW database name and verify it;
  (2) optionally swap it in place of the live database.

.DESCRIPTION
  STEP 1 (default):  -BackupFile X -TargetDatabase RMS_verify
     Restores to a NEW database (refuses if that name already exists), runs DBCC CHECKDB and prints
     row counts of key tables so a person can judge the data. The live database is never touched.

  STEP 2 (-Swap):    -Swap -LiveDatabase RMS -VerifiedDatabase RMS_verify -ApiServiceName RMS-API
     Refuses to run while the API service is running. You must type the live database name to confirm.
     Takes a safety backup of the live database first (to -SafetyBackupFolder), then renames
     live -> <live>_old_<timestamp> and verified -> <live>. Nothing is deleted: the old database stays
     until you drop it yourself.

  -DryRun prints every statement and does only READ-ONLY inspection (RESTORE HEADERONLY / FILELISTONLY
  / VERIFYONLY); it restores, renames and backs up nothing.

  THE API MUST BE STOPPED during a restore or swap. See RESTORE_GUIDE.md.
  Authentication: same convention as backup-database.ps1 (Windows auth, or env-var NAMES for a SQL login).
  NOT RUN BY THE AUTHOR: rehearse on a staging machine first.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Server,
    [string]$BackupFile,
    [string]$TargetDatabase,
    [string]$DataFolder,
    [switch]$Swap,
    [string]$LiveDatabase,
    [string]$VerifiedDatabase,
    [string]$ApiServiceName = 'RMS-API',
    [string]$SafetyBackupFolder,
    [string]$SqlUserEnvVar,
    [string]$SqlPasswordEnvVar,
    [switch]$TrustServerCertificate,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
function Quote-Name([string]$n) { '[' + $n.Replace(']', ']]') + ']' }
function Assert-DbName([string]$n, [string]$label) {
    if ($n -notmatch '^[A-Za-z0-9_\-\. ]{1,128}$') { throw "$label contains unexpected characters." }
}

function Invoke-Sql([string]$Query, [switch]$Csv) {
    $a = @('-S', $Server, '-b', '-Q', $Query)
    if ($Csv) { $a += @('-s', '|', '-W', '-h', '-1') }
    if ($TrustServerCertificate) { $a += '-C' }
    $old = $env:SQLCMDPASSWORD
    try {
        if ($SqlUserEnvVar) {
            $u = [Environment]::GetEnvironmentVariable($SqlUserEnvVar); $p = [Environment]::GetEnvironmentVariable($SqlPasswordEnvVar)
            if (-not $u -or -not $p) { throw "Environment variable(s) '$SqlUserEnvVar' / '$SqlPasswordEnvVar' are empty or not set." }
            $a += @('-U', $u); $env:SQLCMDPASSWORD = $p
        } else { $a += '-E' }
        $out = & sqlcmd @a 2>&1 | Out-String
        return @{ ExitCode = $LASTEXITCODE; Output = $out }
    } finally { $env:SQLCMDPASSWORD = $old }
}

function Confirm-Typed([string]$expected, [string]$prompt) {
    $answer = Read-Host "$prompt (type '$expected' to continue)"
    if ($answer -cne $expected) { throw 'Confirmation did not match. Nothing was changed.' }
}

if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) { throw 'sqlcmd was not found on the PATH.' }
if (($SqlUserEnvVar -and -not $SqlPasswordEnvVar) -or ($SqlPasswordEnvVar -and -not $SqlUserEnvVar)) { throw 'Pass both -SqlUserEnvVar and -SqlPasswordEnvVar, or neither.' }
if ($DryRun) { Write-Host '*** DRY RUN: only read-only inspection, nothing is restored or renamed. ***' -ForegroundColor Yellow }

function Database-Exists([string]$name) {
    $r = Invoke-Sql "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name = N'$($name.Replace("'","''"))';" -Csv
    return ($r.Output.Trim() -ne '0')
}

if (-not $Swap) {
    # ---------------- STEP 1: restore to a NEW database ----------------
    if (-not $BackupFile -or -not $TargetDatabase) { throw 'Step 1 needs -BackupFile and -TargetDatabase.' }
    Assert-DbName $TargetDatabase 'TargetDatabase'
    if (-not (Test-Path -LiteralPath $BackupFile)) { throw "Backup file not found (as seen from this PC): $BackupFile" }
    $bk = $BackupFile.Replace("'", "''")

    if (Database-Exists $TargetDatabase) { throw "A database named '$TargetDatabase' already exists. Choose a NEW name; this script never overwrites." }

    Write-Host 'Verifying the backup file (RESTORE VERIFYONLY)...'
    $v = Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$bk' WITH CHECKSUM;"
    if ($v.ExitCode -ne 0) { throw 'RESTORE VERIFYONLY failed: do not use this backup file.' }

    # Where do the files go? Default: SQL Server's default data/log folders, with names based on the new database.
    $fl = Invoke-Sql "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$bk';" -Csv
    if ($fl.ExitCode -ne 0) { throw 'RESTORE FILELISTONLY failed.' }
    $files = $fl.Output -split "`r?`n" | Where-Object { $_.Trim() -and $_ -notmatch '^-+' } | ForEach-Object { $c = $_ -split '\|'; [pscustomobject]@{ Logical = $c[0]; Type = $c[2] } }
    if (-not $files) { throw 'Could not read the file list of the backup.' }

    $dirs = Invoke-Sql "SET NOCOUNT ON; SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(260)) + '|' + CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(260));" -Csv
    $dp = ($dirs.Output.Trim() -split '\|')
    $dataDir = if ($DataFolder) { $DataFolder } else { $dp[0] }
    $logDir  = if ($DataFolder) { $DataFolder } else { $dp[1] }
    if (-not $dataDir -or -not $logDir) { throw 'Could not determine the data folder: pass -DataFolder.' }

    $moves = @(); $i = 0
    foreach ($f in $files) {
        $i++
        $ext = if ($f.Type -eq 'L') { 'ldf' } elseif ($i -eq 1) { 'mdf' } else { 'ndf' }
        $dir = if ($f.Type -eq 'L') { $logDir } else { $dataDir }
        $target = (Join-Path $dir ("{0}_{1}.{2}" -f ($TargetDatabase -replace '[^A-Za-z0-9_\-]', '_'), $i, $ext)).Replace("'", "''")
        $moves += "MOVE N'$($f.Logical.Replace("'","''"))' TO N'$target'"
    }
    $restore = "RESTORE DATABASE $(Quote-Name $TargetDatabase) FROM DISK = N'$bk' WITH CHECKSUM, " + ($moves -join ', ') + ', STATS = 10;'

    Write-Host "`nWould run:`n  $restore`n"
    if ($DryRun) { Write-Host 'Dry run finished. Nothing was restored.'; exit 0 }

    Confirm-Typed $TargetDatabase "Restore into NEW database '$TargetDatabase' on '$Server'"
    $r = Invoke-Sql $restore
    if ($r.ExitCode -ne 0) { throw 'RESTORE DATABASE failed. The live database was not touched.' }

    Write-Host 'Running DBCC CHECKDB...'
    $c = Invoke-Sql "DBCC CHECKDB ($(Quote-Name $TargetDatabase)) WITH NO_INFOMSGS;"
    if ($c.ExitCode -ne 0) { throw 'DBCC CHECKDB reported problems. Do not swap this database in.' }

    Write-Host "`nRow counts in the restored copy (check they look like the restaurant's real data):"
    $counts = @"
SET NOCOUNT ON;
SELECT 'Orders' AS [Table], COUNT(*) AS [Rows], MAX(OrderDateTime) AS Newest FROM $(Quote-Name $TargetDatabase).dbo.Orders
UNION ALL SELECT 'Payments', COUNT(*), MAX(PaymentDate) FROM $(Quote-Name $TargetDatabase).dbo.Payments
UNION ALL SELECT 'Staff', COUNT(*), NULL FROM $(Quote-Name $TargetDatabase).dbo.Staff
UNION ALL SELECT 'MenuItems', COUNT(*), NULL FROM $(Quote-Name $TargetDatabase).dbo.MenuItems;
"@
    Write-Host (Invoke-Sql $counts).Output
    Write-Host "Restored and checked. The live database was not touched. To put it in service, stop the API and run this script again with -Swap (see RESTORE_GUIDE.md)."
    exit 0
}

# ---------------- STEP 2: swap ----------------
if (-not $LiveDatabase -or -not $VerifiedDatabase) { throw '-Swap needs -LiveDatabase and -VerifiedDatabase.' }
Assert-DbName $LiveDatabase 'LiveDatabase'; Assert-DbName $VerifiedDatabase 'VerifiedDatabase'
if ($LiveDatabase -ieq $VerifiedDatabase) { throw 'Live and verified database names must differ.' }
if (-not $SafetyBackupFolder) { throw '-Swap needs -SafetyBackupFolder (a safety backup of the live database is taken first).' }

$svc = Get-Service -Name $ApiServiceName -ErrorAction SilentlyContinue
if ($svc -and $svc.Status -ne 'Stopped') { throw "Service '$ApiServiceName' is $($svc.Status). Stop the API first (nssm stop $ApiServiceName), then run again." }
if (-not $svc) { Write-Warning "Service '$ApiServiceName' was not found on this PC. Make sure the API is stopped wherever it runs." }

if (-not (Database-Exists $LiveDatabase))     { throw "Live database '$LiveDatabase' does not exist on '$Server'." }
if (-not (Database-Exists $VerifiedDatabase)) { throw "Verified database '$VerifiedDatabase' does not exist on '$Server'." }

$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$oldName = "${LiveDatabase}_old_$stamp"
$safetyFile = (Join-Path $SafetyBackupFolder ("{0}_BEFORE_SWAP_{1}.bak" -f ($LiveDatabase -replace '[^A-Za-z0-9_\-]', '_'), $stamp)).Replace("'", "''")
$live = Quote-Name $LiveDatabase; $ver = Quote-Name $VerifiedDatabase; $old = Quote-Name $oldName

$plan = @(
    "BACKUP DATABASE $live TO DISK = N'$safetyFile' WITH CHECKSUM, INIT;",
    "ALTER DATABASE $live SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
    "ALTER DATABASE $live MODIFY NAME = $old;",
    "ALTER DATABASE $ver MODIFY NAME = $live;",
    "ALTER DATABASE $old SET MULTI_USER;"
)
Write-Host "`nSwap plan on '$Server':"; $plan | ForEach-Object { Write-Host "  $_" }
Write-Host "`nThe old live database is kept as '$oldName'. Physical file names are not changed by a rename."
if ($DryRun) { Write-Host "`nDry run finished. Nothing was changed."; exit 0 }

if (-not (Test-Path -LiteralPath $SafetyBackupFolder)) { New-Item -ItemType Directory -Path $SafetyBackupFolder -Force | Out-Null }
Confirm-Typed $LiveDatabase "THIS REPLACES the live database '$LiveDatabase' with '$VerifiedDatabase'. The API is stopped and a safety backup will be taken"

$b = Invoke-Sql $plan[0]; if ($b.ExitCode -ne 0) { throw 'Safety backup failed. Nothing was changed.' }
$vv = Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$safetyFile' WITH CHECKSUM;"; if ($vv.ExitCode -ne 0) { throw 'Safety backup did not verify. Nothing was changed.' }

foreach ($s in $plan[1..4]) {
    $x = Invoke-Sql $s
    if ($x.ExitCode -ne 0) {
        Write-Error "Step failed: $s`nStop here and inspect the databases on the server before doing anything else. The safety backup is at: $($safetyFile.Replace("''","'"))"
        exit 1
    }
}
Write-Host "Swap done. '$LiveDatabase' is now the restored copy; the previous data is in '$oldName'."
Write-Host "Next: start the API, check /health, sign in, then see RESTORE_GUIDE.md for cleaning up."
