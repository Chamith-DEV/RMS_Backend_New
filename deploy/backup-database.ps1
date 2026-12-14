<#
.SYNOPSIS
  Full backup of the RMS database with CHECKSUM, verification, retention and an optional second copy.

.DESCRIPTION
  * Runs BACKUP DATABASE ... WITH CHECKSUM. It first tries COMPRESSION; if SQL Server answers that
    compression is not supported (error 1844), it repeats the backup WITHOUT compression and logs a note.
    It does not guess from the edition.
  * Verifies the file with RESTORE VERIFYONLY ... WITH CHECKSUM.
  * File name: <Database>_yyyyMMdd_HHmmss.bak
  * Deletes backups of this database older than -RetentionDays from -BackupFolder (and from
    -CopyToFolder), but always keeps the newest -MinKeep files.
  * Appends one line per run to backup.log in -BackupFolder. No secrets are ever written.
  * Exit code 0 = backup, verification (and copy, if requested) succeeded. Non-zero = something failed.

  IMPORTANT: -BackupFolder is written by the SQL Server service, so it must be a folder that the SQL
  Server service account can write to, and this script must be able to see the same path (run it on the
  SQL Server machine, or use a UNC path both can reach). A backup on the same disk as the database is
  NOT a backup: use -CopyToFolder (external drive, cloud-synced folder, network share).

  Authentication: Windows authentication by default (the account running the script). For a SQL login
  pass the NAMES of two environment variables that hold the user name and the password:
     -SqlUserEnvVar RMS_BACKUP_USER -SqlPasswordEnvVar RMS_BACKUP_PASSWORD
  The password is handed to sqlcmd through its SQLCMDPASSWORD variable for that one process only; it
  never appears on a command line or in the log.

  Requires sqlcmd (ODBC sqlcmd 17/18 or go-sqlcmd) on the PATH. Works in Windows PowerShell 5.1.
  NOT RUN BY THE AUTHOR: test on a staging machine first.

.EXAMPLE
  .\backup-database.ps1 -Server ".\SQLEXPRESS" -Database RMS -BackupFolder D:\RMSBackups -RetentionDays 14 -CopyToFolder E:\RMSBackups
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Server,
    [Parameter(Mandatory)][string]$Database,
    [Parameter(Mandatory)][string]$BackupFolder,
    [ValidateRange(1, 3650)][int]$RetentionDays = 14,
    [ValidateRange(1, 1000)][int]$MinKeep = 3,
    [string]$CopyToFolder,
    [string]$SqlUserEnvVar,
    [string]$SqlPasswordEnvVar,
    # Use only when the server certificate is not trusted (e.g. a self-signed SQL Express certificate).
    [switch]$TrustServerCertificate
)

$ErrorActionPreference = 'Stop'
$script:LogFile = $null

function Write-Log([string]$Level, [string]$Message) {
    $line = '{0} [{1}] {2}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Level, $Message
    Write-Host $line
    if ($script:LogFile) {
        try { Add-Content -Path $script:LogFile -Value $line -Encoding UTF8 } catch { }
    }
}

function Quote-Name([string]$Name) { '[' + $Name.Replace(']', ']]') + ']' }

# Runs one T-SQL batch through sqlcmd. Returns @{ ExitCode; Output }.
function Invoke-Sql([string]$Query) {
    $sqlArgs = @('-S', $Server, '-b', '-h', '-1', '-W', '-Q', $Query)
    if ($TrustServerCertificate) { $sqlArgs += '-C' }
    $oldPwd = $env:SQLCMDPASSWORD
    try {
        if ($SqlUserEnvVar) {
            $user = [Environment]::GetEnvironmentVariable($SqlUserEnvVar)
            $pwd2 = [Environment]::GetEnvironmentVariable($SqlPasswordEnvVar)
            if (-not $user -or -not $pwd2) { throw "Environment variable(s) '$SqlUserEnvVar' / '$SqlPasswordEnvVar' are empty or not set." }
            $sqlArgs += @('-U', $user)
            $env:SQLCMDPASSWORD = $pwd2
        } else {
            $sqlArgs += '-E'
        }
        $out = & sqlcmd @sqlArgs 2>&1 | Out-String
        return @{ ExitCode = $LASTEXITCODE; Output = $out }
    } finally {
        $env:SQLCMDPASSWORD = $oldPwd
    }
}

$exit = 0
try {
    if ($Database -notmatch '^[A-Za-z0-9_\-\. ]{1,128}$') { throw "Database name contains unexpected characters." }
    if (($SqlUserEnvVar -and -not $SqlPasswordEnvVar) -or ($SqlPasswordEnvVar -and -not $SqlUserEnvVar)) {
        throw "Pass both -SqlUserEnvVar and -SqlPasswordEnvVar, or neither (Windows authentication)."
    }
    if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) { throw "sqlcmd was not found on the PATH." }

    if (-not (Test-Path -LiteralPath $BackupFolder)) { New-Item -ItemType Directory -Path $BackupFolder -Force | Out-Null }
    $script:LogFile = Join-Path $BackupFolder 'backup.log'
    if ($CopyToFolder -and -not (Test-Path -LiteralPath $CopyToFolder)) { New-Item -ItemType Directory -Path $CopyToFolder -Force | Out-Null }

    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $file = Join-Path $BackupFolder ("{0}_{1}.bak" -f ($Database -replace '[^A-Za-z0-9_\-]', '_'), $stamp)
    $dbq = Quote-Name $Database
    $fileSql = $file.Replace("'", "''")
    Write-Log 'INFO' "Backup started. Server='$Server' Database='$Database' File='$file'"

    # 1. Backup: try compression, fall back only on the specific "not supported" error.
    $compressed = $true
    $q = "BACKUP DATABASE $dbq TO DISK = N'$fileSql' WITH CHECKSUM, COMPRESSION, INIT, STATS = 10;"
    $r = Invoke-Sql $q
    if ($r.ExitCode -ne 0 -and ($r.Output -match '\b1844\b' -or $r.Output -match 'WITH COMPRESSION is not supported')) {
        Write-Log 'WARN' 'This SQL Server does not support backup compression (error 1844). Repeating the backup without compression.'
        $compressed = $false
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
        $q = "BACKUP DATABASE $dbq TO DISK = N'$fileSql' WITH CHECKSUM, NO_COMPRESSION, INIT, STATS = 10;"
        $r = Invoke-Sql $q
    }
    if ($r.ExitCode -ne 0) { throw "BACKUP DATABASE failed (sqlcmd exit code $($r.ExitCode)). First line: $((($r.Output -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)))" }

    # 2. Verify.
    $v = Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$fileSql' WITH CHECKSUM;"
    if ($v.ExitCode -ne 0) { throw "RESTORE VERIFYONLY failed (sqlcmd exit code $($v.ExitCode)). The backup file must not be trusted." }

    $sizeMb = [math]::Round((Get-Item -LiteralPath $file).Length / 1MB, 1)
    Write-Log 'INFO' ("Backup verified. File='{0}' SizeMB={1} Compressed={2}" -f (Split-Path $file -Leaf), $sizeMb, $compressed)

    # 3. Optional second copy (a backup on the same disk is not a backup).
    if ($CopyToFolder) {
        Copy-Item -LiteralPath $file -Destination $CopyToFolder -Force
        $copy = Join-Path $CopyToFolder (Split-Path $file -Leaf)
        if ((Get-Item -LiteralPath $copy).Length -ne (Get-Item -LiteralPath $file).Length) { throw "Copy to '$CopyToFolder' is incomplete (size differs)." }
        Write-Log 'INFO' "Copied to '$CopyToFolder'."
    }

    # 4. Retention (only after a good backup): files of THIS database, older than N days, never the newest MinKeep.
    $prefix = ($Database -replace '[^A-Za-z0-9_\-]', '_') + '_'
    foreach ($folder in @($BackupFolder, $CopyToFolder) | Where-Object { $_ }) {
        $all = Get-ChildItem -LiteralPath $folder -Filter ($prefix + '*.bak') -File | Sort-Object LastWriteTime -Descending
        $old = $all | Select-Object -Skip $MinKeep | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$RetentionDays) }
        foreach ($f in $old) { Remove-Item -LiteralPath $f.FullName -Force; Write-Log 'INFO' "Deleted old backup '$($f.Name)' from '$folder'." }
    }
    Write-Log 'INFO' 'Backup run finished: SUCCESS.'
}
catch {
    $exit = 1
    Write-Log 'ERROR' ("Backup run FAILED: " + $_.Exception.Message)
}
exit $exit
