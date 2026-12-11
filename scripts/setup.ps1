# One-time setup on Windows (PowerShell). Run from the repo root:  .\scripts\setup.ps1
$ErrorActionPreference = "Stop"

Write-Host "Checking tools..."
dotnet --version
node --version
git --version

# Applink-as-a-Skill (proprietary licence: install locally, never commit). Gives Claude Code the
# full Applink API contract, C# templates and the local mock server.
if (-not (Test-Path ".claude/skills/applink")) {
  New-Item -ItemType Directory -Force -Path ".claude/skills" | Out-Null
  # Windows PowerShell 5.1 turns git's progress output on stderr into an error under "Stop"
  $ErrorActionPreference = "Continue"
  git clone --depth 1 https://github.com/hSenidMobileCPaaS/Applink-as-a-Skill .claude/skills/applink 2>&1 | Out-Host
  $ErrorActionPreference = "Stop"
  if ($LASTEXITCODE -ne 0) { throw "git clone of Applink-as-a-Skill failed" }
}

# Local secrets
if (-not (Test-Path ".env")) {
  Copy-Item .env.example .env
  # Cryptographically secure randomness (Get-Random is not): the custodian key must be unguessable.
  $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
  $keyBytes = New-Object byte[] 32; $rng.GetBytes($keyBytes)
  $tokBytes = New-Object byte[] 24; $rng.GetBytes($tokBytes)
  $key = [Convert]::ToBase64String($keyBytes)
  $tok = [Convert]::ToBase64String($tokBytes).Replace('+', '-').Replace('/', '_').TrimEnd('=')
  (Get-Content .env) -replace '^CUSTODIAN_KEY=.*', "CUSTODIAN_KEY=$key" -replace '^CUSTODIAN_TOKEN=.*', "CUSTODIAN_TOKEN=$tok" | Set-Content .env
  Write-Host "Created .env with a fresh custodian key and token (dev only)."
}

# Native tools write notices to stderr; check exit codes instead of relying on "Stop"
$ErrorActionPreference = "Continue"
dotnet restore Ekota.sln
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }
dotnet build Ekota.sln
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }
Push-Location web
npm install 2>&1 | Out-Host
$npmExit = $LASTEXITCODE
Pop-Location
if ($npmExit -ne 0) { throw "npm install failed" }
$ErrorActionPreference = "Stop"

Write-Host "Done. Start everything with:  .\scripts\dev.ps1"
