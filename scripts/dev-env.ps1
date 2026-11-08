# Source this file from a fresh Windows clone: . .\scripts\dev-env.ps1
# No SDK installation, credentials or certificate commands.
# Existing explicitly configured CLI Home / test asset directories remain untouched.
# PowerShell must be allowed to run this script; the documented route is a per-process
# execution-policy override: Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
$ofdrwDevRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = Join-Path $ofdrwDevRoot 'artifacts\dotnet-home' }
# XDG_DATA_HOME is not consulted by the Windows .NET host; it is kept for parity with dev-env.sh.
if (-not $env:XDG_DATA_HOME) { $env:XDG_DATA_HOME = Join-Path $ofdrwDevRoot 'artifacts\xdg-data' }
if (-not $env:OFDRW_TEST_ASSET_DIR) { $env:OFDRW_TEST_ASSET_DIR = Join-Path $ofdrwDevRoot 'artifacts\test-assets' }
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME, $env:XDG_DATA_HOME, $env:OFDRW_TEST_ASSET_DIR | Out-Null
Write-Host "OFDRW.NET dev environment: DOTNET_CLI_HOME=$env:DOTNET_CLI_HOME; OFDRW_TEST_ASSET_DIR=$env:OFDRW_TEST_ASSET_DIR"
Remove-Variable ofdrwDevRoot
