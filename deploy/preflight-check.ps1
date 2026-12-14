<#
.SYNOPSIS
  READ-ONLY go-live check for a customer PC. Prints a PASS / WARN / FAIL table. Never prints a secret.

.DESCRIPTION
  Changes nothing and does not connect to the database (the API's /health does that, and only reports
  up/down). Environment variables are looked up by NAME in this order:
     1. the service's own environment, stored by the service manager in the registry
        (HKLM\SYSTEM\CurrentControlSet\Services\<name>\Environment, or NSSM's ...\Parameters\AppEnvironmentExtra),
     2. this PowerShell session's environment.
  Reading the service registry key needs an elevated (Administrator) PowerShell.
  Values are used only for yes/no tests ("is the key at least 32 characters?", "does the connection
  string contain Encrypt=True?"). They are never printed or logged.

  Exit code: 0 = no FAIL, 1 = at least one FAIL.
  NOT RUN BY THE AUTHOR: try it on a staging machine and adjust the defaults to your layout.

.EXAMPLE
  .\preflight-check.ps1 -ApiServiceName RMS-API -ApiUrl http://127.0.0.1:5277 -FrontendUrl http://127.0.0.1:3000 `
      -PublicUrl https://rms.local -ExpectedPorts 443,5277,3000 -BackupFolder D:\RMSBackups
#>
[CmdletBinding()]
param(
    [string]$ApiServiceName = 'RMS-API',
    [string]$FrontendServiceName = 'RMS-Frontend',
    [string]$ApiUrl = 'http://127.0.0.1:5277',
    [string]$FrontendUrl = 'http://127.0.0.1:3000',
    # What tablets and tills type (optional). Checked for /health and /config.js too.
    [string]$PublicUrl,
    [int[]]$ExpectedPorts = @(5277, 3000),
    [string]$BackupTaskName = 'RMS Database Backup',
    [string]$BackupFolder,
    [int]$MaxBackupAgeHours = 30,
    # 'SingleOrigin' = reverse proxy, Cors__AllowedOrigins stays empty. 'TwoOrigin' = Cors__AllowedOrigins required.
    [ValidateSet('SingleOrigin', 'TwoOrigin')][string]$Layout = 'SingleOrigin'
)

$results = New-Object System.Collections.Generic.List[object]
function Add-Result([string]$Check, [string]$Status, [string]$Detail) {
    $results.Add([pscustomobject]@{ Status = $Status; Check = $Check; Detail = $Detail })
}

# ---- environment of the API service (names -> values, values kept in memory only) ----
function Get-ServiceEnv([string]$svcName) {
    $map = @{}
    $base = "HKLM:\SYSTEM\CurrentControlSet\Services\$svcName"
    foreach ($path in @($base, "$base\Parameters")) {
        foreach ($valueName in @('Environment', 'AppEnvironmentExtra')) {
            try {
                $v = (Get-ItemProperty -Path $path -Name $valueName -ErrorAction Stop).$valueName
                foreach ($line in @($v)) {
                    $i = ([string]$line).IndexOf('=')
                    if ($i -gt 0) { $map[([string]$line).Substring(0, $i)] = ([string]$line).Substring($i + 1) }
                }
            } catch { }
        }
    }
    return $map
}
$svcEnv = Get-ServiceEnv $ApiServiceName
$serviceKeyReadable = Test-Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ApiServiceName"
function Get-Setting([string]$name) {
    if ($svcEnv.ContainsKey($name)) { return $svcEnv[$name] }
    return [Environment]::GetEnvironmentVariable($name)
}

# ---- 1. API service and frontend service ----
foreach ($pair in @(@($ApiServiceName, 'API service'), @($FrontendServiceName, 'Frontend service'))) {
    $s = Get-Service -Name $pair[0] -ErrorAction SilentlyContinue
    if (-not $s) { Add-Result $pair[1] 'FAIL' "Service '$($pair[0])' not found." }
    elseif ($s.Status -ne 'Running') { Add-Result $pair[1] 'FAIL' "Service '$($pair[0])' is $($s.Status)." }
    elseif ($s.StartType -ne 'Automatic') { Add-Result $pair[1] 'WARN' "Running, but start type is $($s.StartType), not Automatic." }
    else { Add-Result $pair[1] 'PASS' "'$($pair[0])' running, start type Automatic." }
}

# ---- 2. Environment variables (names only) ----
if (-not $serviceKeyReadable) {
    Add-Result 'Service environment' 'WARN' "Could not find the registry key of '$ApiServiceName' (not installed, or not elevated). Using this session's variables only."
}
$required = @('ASPNETCORE_ENVIRONMENT', 'ConnectionStrings__DefaultConnection', 'Jwt__Key', 'Jwt__Issuer', 'Jwt__Audience',
              'Bootstrap__AdminUsername', 'ASPNETCORE_URLS')
foreach ($n in $required) {
    if ([string]::IsNullOrWhiteSpace((Get-Setting $n))) {
        # Issuer/Audience have defaults in appsettings.json; first-start Admin vars are only needed until an Admin exists.
        $sev = if ($n -in @('Jwt__Issuer', 'Jwt__Audience', 'Bootstrap__AdminUsername')) { 'WARN' } else { 'FAIL' }
        $why = switch ($n) {
            'Jwt__Issuer' { 'not set here (appsettings.json default is used)' }
            'Jwt__Audience' { 'not set here (appsettings.json default is used)' }
            'Bootstrap__AdminUsername' { 'not set (fine once a real Admin exists; needed for the first start)' }
            default { 'NOT SET' }
        }
        Add-Result "Env $n" $sev $why
    } else { Add-Result "Env $n" 'PASS' 'set' }
}
if ((Get-Setting 'ASPNETCORE_ENVIRONMENT') -and (Get-Setting 'ASPNETCORE_ENVIRONMENT') -ne 'Production') {
    Add-Result 'ASPNETCORE_ENVIRONMENT' 'FAIL' "Must be Production on a customer PC (it is not)."
}

# ---- 3. Jwt__Key (length only) ----
$jwt = Get-Setting 'Jwt__Key'
if ($jwt) {
    $bytes = [Text.Encoding]::UTF8.GetByteCount($jwt)
    if ($bytes -lt 32) { Add-Result 'Jwt__Key length' 'FAIL' "$bytes bytes (minimum 32; use 48 or more)." }
    elseif ($bytes -lt 48) { Add-Result 'Jwt__Key length' 'WARN' "$bytes bytes (>= 32 passes; the guide recommends 48+)." }
    else { Add-Result 'Jwt__Key length' 'PASS' "$bytes bytes." }
}

# ---- 4. Connection string hygiene (yes/no only) ----
$cs = Get-Setting 'ConnectionStrings__DefaultConnection'
if ($cs) {
    if ($cs -match '(?i)TrustServerCertificate\s*=\s*(True|Yes)') { Add-Result 'Connection: certificate' 'WARN' 'TrustServerCertificate is on. Use Encrypt=True with a trusted certificate.' }
    elseif ($cs -match '(?i)Encrypt\s*=\s*(True|Yes|Strict)') { Add-Result 'Connection: certificate' 'PASS' 'Encrypt is on and the certificate is not blindly trusted.' }
    else { Add-Result 'Connection: certificate' 'WARN' 'Encrypt=True is not present.' }
    if ($cs -match '(?i)(User Id|UID)\s*=\s*sa\s*(;|$)') { Add-Result 'Connection: login' 'FAIL' "Uses the 'sa' login. Create a least-privilege login (INSTALL_BACKEND.md)." }
}
$hosts = Get-Setting 'AllowedHosts'
if ([string]::IsNullOrWhiteSpace($hosts) -or $hosts.Trim() -eq '*') { Add-Result 'AllowedHosts' 'WARN' "Empty or '*': set the real host name(s)." } else { Add-Result 'AllowedHosts' 'PASS' 'set' }
$cors0 = Get-Setting 'Cors__AllowedOrigins__0'
if ($Layout -eq 'TwoOrigin' -and -not $cors0) { Add-Result 'Cors__AllowedOrigins__0' 'FAIL' 'Two-origin layout needs the frontend origin listed.' }
if ($Layout -eq 'SingleOrigin' -and $cors0)   { Add-Result 'Cors__AllowedOrigins__0' 'WARN' 'Single-origin layout should leave CORS empty.' }
if ($Layout -eq 'SingleOrigin' -and (Get-Setting 'ForwardedHeaders__Enabled') -notmatch '(?i)^true$') {
    Add-Result 'ForwardedHeaders__Enabled' 'WARN' 'Behind a reverse proxy this should be true, or every user shares one login rate-limit bucket.'
}

# ---- 5. HTTP checks ----
function Test-Http([string]$Url, [int]$TimeoutSec = 8) {
    try { return Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec $TimeoutSec -ErrorAction Stop }
    catch { if ($_.Exception.Response) { return $_.Exception.Response } else { return $null } }
}
function Check-Health([string]$label, [string]$baseUrl) {
    $r = Test-Http ($baseUrl.TrimEnd('/') + '/health')
    if (-not $r) { Add-Result $label 'FAIL' "No answer from $baseUrl/health"; return }
    $code = [int]$r.StatusCode
    if ($code -eq 200) { Add-Result $label 'PASS' '200 (status ok, database up).' }
    elseif ($code -eq 503) { Add-Result $label 'FAIL' '503: the API is running but cannot reach the database.' }
    else { Add-Result $label 'FAIL' "HTTP $code" }
}
Check-Health 'API /health (local)' $ApiUrl

function Check-Config([string]$label, [string]$baseUrl) {
    $r = Test-Http ($baseUrl.TrimEnd('/') + '/config.js')
    if (-not $r) { Add-Result $label 'FAIL' "No answer from $baseUrl/config.js"; return }
    if ([int]$r.StatusCode -ne 200) { Add-Result $label 'FAIL' "HTTP $([int]$r.StatusCode)"; return }
    $body = [string]$r.Content
    if ($body -match 'https?://') { Add-Result $label 'PASS' '200 and contains an http(s) API address.' }
    else { Add-Result $label 'FAIL' '200 but no API address inside: RMS_API_URL / rms.config.json missing or invalid.' }
}
Check-Config 'Frontend /config.js (local)' $FrontendUrl

if ($PublicUrl) {
    Check-Config 'Frontend /config.js (public)' $PublicUrl
    $r = Test-Http ($PublicUrl.TrimEnd('/') + '/api/auth/login')
    if (-not $r) { Add-Result 'Proxy -> API (/api)' 'FAIL' 'No answer through the public address.' }
    elseif ([int]$r.StatusCode -in 404, 502, 503, 504) { Add-Result 'Proxy -> API (/api)' 'FAIL' "HTTP $([int]$r.StatusCode): /api is not reaching the API." }
    else { Add-Result 'Proxy -> API (/api)' 'PASS' "API answered (HTTP $([int]$r.StatusCode); a GET on login is expected to be refused)." }
    if ($PublicUrl -match '^https://') {
        $h = Test-Http ($PublicUrl.TrimEnd('/') + '/config.js')
        if ($h -and $h.Headers) { Add-Result 'Public TLS' 'PASS' 'HTTPS answered with a certificate this PC trusts. Also test from a tablet.' }
    } else { Add-Result 'Public TLS' 'WARN' 'Public address is plain http: passwords and tokens cross the network unencrypted.' }
}

# ---- 6. Ports ----
foreach ($p in $ExpectedPorts) {
    $l = Get-NetTCPConnection -State Listen -LocalPort $p -ErrorAction SilentlyContinue
    if ($l) {
        $addrs = ($l | Select-Object -ExpandProperty LocalAddress -Unique) -join ', '
        Add-Result "Port $p" 'PASS' "listening on $addrs"
    } else { Add-Result "Port $p" 'FAIL' 'nothing is listening.' }
}

# ---- 7. Backup task and newest backup ----
$t = Get-ScheduledTask -TaskName $BackupTaskName -ErrorAction SilentlyContinue
if (-not $t) { Add-Result 'Backup task' 'FAIL' "Scheduled task '$BackupTaskName' not found (register-backup-task.ps1)." }
else {
    $info = Get-ScheduledTaskInfo -TaskName $BackupTaskName
    if ($t.State -eq 'Disabled') { Add-Result 'Backup task' 'FAIL' 'Task exists but is disabled.' }
    elseif ($info.LastRunTime -lt (Get-Date '2000-01-01')) { Add-Result 'Backup task' 'WARN' 'Task exists but has never run: run it once now (Start-ScheduledTask).' }
    elseif ($info.LastTaskResult -ne 0) { Add-Result 'Backup task' 'FAIL' ("Last result code {0} at {1}." -f $info.LastTaskResult, $info.LastRunTime) }
    else { Add-Result 'Backup task' 'PASS' ("Last run {0}, result 0." -f $info.LastRunTime) }
}
if ($BackupFolder) {
    $newest = Get-ChildItem -LiteralPath $BackupFolder -Filter '*.bak' -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $newest) { Add-Result 'Newest backup' 'FAIL' "No .bak file in $BackupFolder." }
    elseif ($newest.LastWriteTime -lt (Get-Date).AddHours(-$MaxBackupAgeHours)) { Add-Result 'Newest backup' 'FAIL' "Newest is from $($newest.LastWriteTime): older than $MaxBackupAgeHours h." }
    else { Add-Result 'Newest backup' 'PASS' ("{0}, {1} MB" -f $newest.LastWriteTime, [math]::Round($newest.Length / 1MB, 1)) }
}

# ---- 8. Time zone ----
$tz = (Get-TimeZone).Id
if ($tz -eq 'Sri Lanka Standard Time') { Add-Result 'PC time zone' 'PASS' $tz } else { Add-Result 'PC time zone' 'WARN' "$tz (the app default is Asia/Colombo; confirm this is intended)." }

# ---- output ----
Write-Host ''
$results | Sort-Object @{ Expression = { switch ($_.Status) { 'FAIL' { 0 } 'WARN' { 1 } default { 2 } } } }, Check |
    Format-Table -AutoSize -Wrap Status, Check, Detail | Out-String -Width 200 | Write-Host
$fail = @($results | Where-Object Status -eq 'FAIL').Count
$warn = @($results | Where-Object Status -eq 'WARN').Count
Write-Host ("Result: {0} FAIL, {1} WARN, {2} PASS. No secret values were printed." -f $fail, $warn, @($results | Where-Object Status -eq 'PASS').Count)
if ($fail -gt 0) { exit 1 } else { exit 0 }
