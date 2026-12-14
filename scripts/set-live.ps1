# Switch .env between the official Applink mock and the live platform.
#   .\scripts\set-live.ps1            # Live: asks for the API key once (hidden), sets the live SMS and Subscription URLs
#   .\scripts\set-live.ps1 -NewKey    # Live, and replace the stored API key
#   .\scripts\set-live.ps1 -Mock      # back to the local mock (keeps the key in .env)
# Restart the API afterwards. USSD stays off: Applink has paused USSD (support, 14 Dec 2026).
# Prints no key.
param([switch]$Mock, [switch]$NewKey)
$ErrorActionPreference = "Stop"
Set-Location (Split-Path $PSScriptRoot -Parent)
if (-not (Test-Path .env)) { throw ".env missing: run .\scripts\setup.ps1 first" }

$lines = @(Get-Content .env)
function Set-EnvValue([string]$name, [string]$value) {
  if ($script:lines -match "^$name=") { $script:lines = $script:lines -replace "^$name=.*", "$name=$value" }
  else { $script:lines += "$name=$value" }
}
function Get-EnvValue([string]$name) {
  $line = $script:lines | Where-Object { $_ -like "$name=*" } | Select-Object -First 1
  if ($line) { ($line -replace "^$name=", '').Trim() } else { '' }
}

$live = @{
  APPLINK_SMS_SEND_URL                = "https://api.applink.com.bd/sms/send"
  APPLINK_SUBSCRIPTION_SEND_URL       = "https://api.applink.com.bd/subscription/send"
  APPLINK_SUBSCRIPTION_QUERY_BASE_URL = "https://api.applink.com.bd/subscription/query-base"
}

if ($Mock) {
  Set-EnvValue APPLINK_MODE Mock
  foreach ($n in $live.Keys) { Set-EnvValue $n '' }
  $lines | Set-Content .env
  Write-Host "APPLINK_MODE=Mock: calls go to the local mock again. Restart the API."
  return
}

if ($NewKey -or -not (Get-EnvValue APPLINK_PASSWORD)) {
  $secure = Read-Host "Paste the API key from Applink's approval email (hidden)" -AsSecureString
  $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
  try { $key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr).Trim() }
  finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
  if (-not $key) { throw "No key entered; .env unchanged." }
  if ($key -notmatch '^[0-9a-fA-F]{32}$') { Write-Warning "The key is not 32 hex characters; check that it was copied whole." }
  Set-EnvValue APPLINK_PASSWORD $key
  $key = $null
}

Set-EnvValue APPLINK_MODE Live
foreach ($n in $live.Keys) { Set-EnvValue $n $live[$n] }
Set-EnvValue APPLINK_USSD_SEND_URL ''
$lines | Set-Content .env
Write-Host "APPLINK_MODE=Live with SMS and Subscription (USSD off). Restart the API, then run .\scripts\golive-check.ps1."
