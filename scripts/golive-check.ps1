# Pre-flight before any live Applink test or the live demo (plan: "Hosting chain" and "Go-live checklist").
# Prints PASS / FAIL / WARN per check and never prints a secret.
#
#   .\scripts\golive-check.ps1
#   .\scripts\golive-check.ps1 -SkipPublic     # tunnel / Render not up yet
param(
  [string]$PublicUrl = "https://ekota-api.onrender.com",
  [string]$AllowedIp = "",   # default: APPLINK_ALLOWED_IP in .env (kept out of the repo)
  [string]$LocalApi = "http://localhost:5080",
  [string]$Custodian = "http://localhost:5090",
  [switch]$SkipPublic
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$failures = 0

function Report([string]$status, [string]$what) {
  $color = @{ PASS = "Green"; FAIL = "Red"; WARN = "Yellow" }[$status]
  Write-Host ("[{0}] {1}" -f $status, $what) -ForegroundColor $color
  if ($status -eq "FAIL") { $script:failures++ }
}

# 1. Configuration (.env), values never printed
$envFile = Join-Path $root ".env"
$cfg = @{}
if (Test-Path $envFile) {
  Get-Content $envFile | Where-Object { $_ -match '^[A-Z_]+=' } | ForEach-Object {
    $k, $v = $_ -split '=', 2; $cfg[$k] = $v.Trim()
  }
  Report PASS ".env found"
} else { Report FAIL ".env missing: run .\scripts\setup.ps1" }

$live = $cfg["APPLINK_MODE"] -eq "Live"
Report $(if ($live) { "PASS" } else { "WARN" }) ("APPLINK_MODE={0}" -f $(if ($cfg["APPLINK_MODE"]) { $cfg["APPLINK_MODE"] } else { "(unset: Mock)" }))
Report $(if ($cfg["APPLINK_APP_ID"]) { "PASS" } else { "FAIL" }) "APPLINK_APP_ID set"
if ($live) {
  Report $(if ($cfg["APPLINK_PASSWORD"]) { "PASS" } else { "FAIL" }) "APPLINK_PASSWORD set (API key from the approval email)"
  Report $(if ($cfg["APPLINK_SMS_SEND_URL"] -like "https://api.applink.com.bd/*") { "PASS" } else { "FAIL" }) "APPLINK_SMS_SEND_URL points at api.applink.com.bd"
  Report $(if ($cfg["APPLINK_SUBSCRIPTION_SEND_URL"] -like "https://api.applink.com.bd/*") { "PASS" } else { "WARN" }) "APPLINK_SUBSCRIPTION_SEND_URL set (ekota join / stop answer 'try again later' without it)"
  Report $(if ($cfg["APPLINK_SUBSCRIPTION_QUERY_BASE_URL"] -like "https://api.applink.com.bd/*") { "PASS" } else { "WARN" }) "APPLINK_SUBSCRIPTION_QUERY_BASE_URL set (the monthly reminder checks the base size first)"
}
Report $(if ($cfg["APPLINK_CALLBACK_KEY"]) { "PASS" } else { "WARN" }) "APPLINK_CALLBACK_KEY set (without it anyone who finds the public URL can post forged reports; set-live.ps1 -CallbackBase makes one)"
Report $(if ($cfg["CUSTODIAN_KEY"]) { "PASS" } else { "FAIL" }) "CUSTODIAN_KEY set"
Report $(if ($cfg["CONSENT_KEY"]) { "PASS" } else { "WARN" }) "CONSENT_KEY set (run .\scripts\setup.ps1 -RotateKeys to add one)"
Report $(if ($cfg["CUSTODIAN_TOKEN"] -and $cfg["CUSTODIAN_TOKEN"] -ne "change-me-random") { "PASS" } else { "FAIL" }) "CUSTODIAN_TOKEN set and not the placeholder"

# 2. Egress IP must be the allow-listed one, or Applink answers E1303
if (-not $AllowedIp) { $AllowedIp = $cfg["APPLINK_ALLOWED_IP"] }
if (-not $AllowedIp) { Report WARN "APPLINK_ALLOWED_IP not set in .env: cannot check the egress IP against Applink's allow-list" }
else { try {
  $ip = (Invoke-RestMethod -TimeoutSec 10 "https://api.ipify.org").Trim()
  if ($ip -eq $AllowedIp) { Report PASS "Public IP is the allow-listed $AllowedIp" }
  else { Report FAIL "Public IP is $ip, not ${AllowedIp}: email Applink support with the new IP before testing" }
} catch { Report FAIL "Could not read the public IP from api.ipify.org" } }

# 3. Local processes
foreach ($svc in @(@{ Name = "API"; Url = "$LocalApi/health" }, @{ Name = "Custodian"; Url = "$Custodian/health" })) {
  try { Invoke-RestMethod -TimeoutSec 5 $svc.Url | Out-Null; Report PASS "$($svc.Name) answers $($svc.Url)" }
  catch { Report FAIL "$($svc.Name) not answering at $($svc.Url): run .\scripts\dev.ps1" }
}

# 4. Public front door: Render (Caddy) -> tunnel -> this laptop. A sleeping free instance takes about a minute.
if (-not $SkipPublic) {
  try {
    $h = Invoke-RestMethod -TimeoutSec 90 "$PublicUrl/health"
    if ($h.service -eq "ekota-api") { Report PASS "$PublicUrl reaches this API through the tunnel" }
    else { Report FAIL "$PublicUrl answered, but not as ekota-api: check the Caddy command on Render" }
  } catch { Report FAIL "$PublicUrl/health unreachable: is the tunnel running and the Render command up to date?" }

  # Probe the guard with the harmless /api/demo/ping (same filter as the reset), never with the reset itself:
  # if the guard were broken, probing the reset would wipe the demo data.
  try {
    $r = Invoke-WebRequest -UseBasicParsing -TimeoutSec 30 "$PublicUrl/api/demo/ping"
    Report FAIL "Laptop-only endpoints (demo reset) are reachable from the public URL (HTTP $($r.StatusCode))"
  } catch {
    $code = [int]$_.Exception.Response.StatusCode
    if ($code -in 403, 404) { Report PASS "Laptop-only endpoints refused from the public URL (HTTP $code)" }
    else { Report WARN "Laptop-only endpoint check inconclusive (HTTP $code)" }
  }
}

Write-Host ""
Write-Host "Manual: the whitelisted test phone in hand; Applink smoke test: .claude/skills/applink/scripts/smoke-test.ps1"
if ($failures -gt 0) { Write-Host "$failures check(s) failed." -ForegroundColor Red; exit 1 }
Write-Host "All checks passed." -ForegroundColor Green
