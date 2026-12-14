<#
.SYNOPSIS
  Registers a daily Windows Scheduled Task that runs backup-database.ps1.

.DESCRIPTION
  Run once in an elevated PowerShell. By default the task runs as SYSTEM (no password stored anywhere),
  which means the backup must use Windows authentication and SYSTEM needs backup rights in SQL Server
  (see INSTALL_BACKEND.md, "Backups"). To use a SQL login instead, set the two environment variables
  named by -SqlUserEnvVar / -SqlPasswordEnvVar at MACHINE level (readable by local administrators:
  restrict who has admin rights on the PC), and the task will pass only the variable NAMES.

  To run as a specific Windows account, add -PromptForCredential: you are asked for the password once
  and Windows stores it for the task; this script never sees it in a file.

  Use -WhatIf to see what would be registered without changing anything.
  NOT RUN BY THE AUTHOR: test on a staging machine first.

.EXAMPLE
  .\register-backup-task.ps1 -Server ".\SQLEXPRESS" -Database RMS -BackupFolder D:\RMSBackups `
      -CopyToFolder E:\RMSBackups -Time 02:30
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$Server,
    [Parameter(Mandatory)][string]$Database,
    [Parameter(Mandatory)][string]$BackupFolder,
    [ValidatePattern('^([01]\d|2[0-3]):[0-5]\d$')][string]$Time = '02:00',
    [string]$TaskName = 'RMS Database Backup',
    [int]$RetentionDays = 14,
    [string]$CopyToFolder,
    [string]$SqlUserEnvVar,
    [string]$SqlPasswordEnvVar,
    [switch]$TrustServerCertificate,
    [switch]$PromptForCredential
)

$ErrorActionPreference = 'Stop'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Error 'Run this script in an elevated (Administrator) PowerShell.'; exit 1 }

$backupScript = Join-Path $PSScriptRoot 'backup-database.ps1'
if (-not (Test-Path -LiteralPath $backupScript)) { Write-Error "backup-database.ps1 not found next to this script."; exit 1 }

function Q([string]$s) { '"' + $s.Replace('"', '\"') + '"' }
$argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Q $backupScript),
    '-Server', (Q $Server), '-Database', (Q $Database), '-BackupFolder', (Q $BackupFolder),
    '-RetentionDays', $RetentionDays)
if ($CopyToFolder)           { $argList += @('-CopyToFolder', (Q $CopyToFolder)) }
if ($SqlUserEnvVar)          { $argList += @('-SqlUserEnvVar', $SqlUserEnvVar, '-SqlPasswordEnvVar', $SqlPasswordEnvVar) }
if ($TrustServerCertificate) { $argList += '-TrustServerCertificate' }

$action  = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ($argList -join ' ')
$trigger = New-ScheduledTaskTrigger -Daily -At ([datetime]::ParseExact($Time, 'HH:mm', $null))
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 2) -MultipleInstances IgnoreNew

if ($PSCmdlet.ShouldProcess($TaskName, "Register daily task at $Time")) {
    if ($PromptForCredential) {
        $cred = Get-Credential -Message 'Windows account that will run the backup task'
        Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings `
            -User $cred.UserName -Password $cred.GetNetworkCredential().Password -RunLevel Highest -Force | Out-Null
    } else {
        $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
        Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force | Out-Null
    }
    Write-Host "Task '$TaskName' registered: daily at $Time."
    Write-Host "Test it now:  Start-ScheduledTask -TaskName '$TaskName'   then read backup.log in $BackupFolder"
    Write-Host "A backup on the same disk is not a backup: make sure -CopyToFolder points to another device, and that someone checks it."
}
