# Packs Ofdrw.Net and all constituent class libraries into a local directory (never publishes externally).
[CmdletBinding()]
param(
    [string]$OutputDir = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot 'artifacts\nuget'
}
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'

if (Test-Path $OutputDir) {
    Remove-Item -Path (Join-Path $OutputDir '*.nupkg') -Force -ErrorAction SilentlyContinue
} else {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
}

$srcProjects = Get-ChildItem -Path (Join-Path $repoRoot 'src') -Filter '*.csproj' -Recurse | Sort-Object Name
$umbrella = Join-Path $repoRoot 'src\Ofdrw.Net\Ofdrw.Net.csproj'
Write-Host "Building $umbrella ($Configuration)..."
& dotnet build $umbrella -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

foreach ($proj in $srcProjects) {
    Write-Host "Packing $($proj.Name) -> $OutputDir ..."
    & dotnet pack $proj.FullName -c $Configuration -o $OutputDir --no-build --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet pack failed for $($proj.Name) with exit code $LASTEXITCODE"
    }
}

Get-ChildItem -Path $OutputDir -Filter '*.nupkg' | Sort-Object Name | Select-Object Name, Length | Format-Table -AutoSize
