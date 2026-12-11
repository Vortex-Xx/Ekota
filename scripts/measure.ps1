# Measures server time for the proposal ("report only what we measure"). Run on the demo laptop with the
# full stack up (.\scripts\dev.ps1). Reads the API's "Server-Timing: app;dur=<ms>" header.
#
#   .\scripts\measure.ps1               # 100 reports through the simulator + 100 Applink-shaped callbacks
#   .\scripts\measure.ps1 -Reset        # reset the demo data before and after (local only)
#   .\scripts\measure.ps1 -HelpOnly     # no sealing (checks the script itself; numbers are not representative)
#
# "Report" = the simulator SMS endpoint, which waits until the report is sealed (custodian call, AES-GCM,
# SQLite write, and the unlock when a bucket reaches k). "Callback ack" = POST /sms/receive, which Applink
# times: it must answer S1000 fast and does the work after answering.
param(
  [string]$Api = "http://localhost:5080",
  [int]$Count = 100,
  [switch]$Reset,
  [switch]$HelpOnly
)
$ErrorActionPreference = "Stop"

function Get-ServerMs($response) {
  $raw = [string]$response.Headers["Server-Timing"]
  if ($raw -match 'dur=([0-9.]+)') { return [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture) }
  throw "No Server-Timing header from $Api"
}

function Get-Stats([string]$name, [double[]]$values) {
  $sorted = $values | Sort-Object
  $p = { param($q) $sorted[[Math]::Min($sorted.Count - 1, [Math]::Ceiling($q * $sorted.Count) - 1)] }
  [pscustomobject]@{
    Measure = $name; N = $sorted.Count
    P50ms = [Math]::Round((& $p 0.50), 1); P95ms = [Math]::Round((& $p 0.95), 1); Maxms = [Math]::Round($sorted[-1], 1)
  }
}

function Send-Json($path, $body) {
  Invoke-WebRequest -UseBasicParsing -Method Post -Uri "$Api$path" -ContentType "application/json" `
    -Body ($body | ConvertTo-Json -Compress)
}

# A setting from the environment, else from .env (the API only accepts callbacks that match it).
function Get-Setting($name) {
  $value = [Environment]::GetEnvironmentVariable($name)
  if (-not $value -and (Test-Path ".env")) {
    $line = Get-Content .env | Where-Object { $_ -match "^$name=" } | Select-Object -First 1
    if ($line) { $value = ($line -split '=', 2)[1].Trim() }
  }
  $value
}

$appId = Get-Setting "APPLINK_APP_ID"
# With APPLINK_CALLBACK_KEY set, callbacks need ?key=... exactly as the portal URLs carry it. Never printed.
$callbackKey = Get-Setting "APPLINK_CALLBACK_KEY"
$receivePath = if ($callbackKey) { "/sms/receive?key=" + [uri]::EscapeDataString($callbackKey) } else { "/sms/receive" }

Invoke-RestMethod "$Api/health" | Out-Null
if ($Reset) { Invoke-RestMethod -Method Post "$Api/api/demo/reset" | Out-Null }

# Factories 7000-7019 (not the demo factories): 5 reports each, so every bucket opens once.
$report = foreach ($i in 0..($Count - 1)) {
  $text = if ($HelpOnly) { "hello" } else { "ekota {0} 1 1" -f (7000 + ($i % 20)) }
  Get-ServerMs (Send-Json "/api/sim/sms" @{ from = ("sim-m{0:d3}" -f $i); text = $text })
}

# Applink-shaped callbacks from simulator addresses, so no real SMS goes out.
$ack = foreach ($i in 0..($Count - 1)) {
  $text = if ($HelpOnly) { "hello" } else { "ekota {0} 2 1" -f (7000 + ($i % 20)) }
  Get-ServerMs (Send-Json $receivePath @{
      version = "1.0"; applicationId = $appId; sourceAddress = ("tel:sim-c{0:d3}" -f $i); message = $text
      requestId = "measure-{0}-{1}" -f [DateTime]::UtcNow.Ticks, $i; encoding = "0" })
}

$results = @((Get-Stats "Report, sealed end to end" $report), (Get-Stats "Applink callback ack" $ack))
$results | Format-Table -AutoSize
"Measured {0:yyyy-MM-dd HH:mm}. Threshold k comes from SEAL_THRESHOLD." -f (Get-Date)

if ($Reset) {
  Start-Sleep -Seconds 2   # let the queued callback work finish first
  Invoke-RestMethod -Method Post "$Api/api/demo/reset" | Out-Null
}
