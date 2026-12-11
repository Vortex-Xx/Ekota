# Starts the Applink mock, the custodian, the API and the web dev server, each in its own window.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

# Load .env into this session so child processes inherit it
Get-Content (Join-Path $root ".env") | Where-Object { $_ -match '^[A-Z_]+=' } | ForEach-Object {
  $name, $value = $_ -split '=', 2
  [Environment]::SetEnvironmentVariable($name, $value)
}

Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; node .claude/skills/applink/scripts/mock-applink.mjs --port 8089"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; dotnet run --project src/Ekota.Custodian --urls http://localhost:5090"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project src/Ekota.Api --urls http://localhost:5080"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root/web'; npm run dev"

Write-Host "Mock :8089 | Custodian :5090 | API :5080 | Web :5173 (http://localhost:5173/#/dashboard)"
