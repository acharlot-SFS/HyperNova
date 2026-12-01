# Tests, then builds a self-contained copy of Nova in dist\Nova. (Releases: release.ps1.)
[CmdletBinding()]
param([switch]$SkipTests)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root "dist\Nova"

if (-not $SkipTests) {
    dotnet test (Join-Path $root "tests\Nova.Core.Tests")
    if ($LASTEXITCODE -ne 0) { throw "Tests failed, so nothing was published." }
}

if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }
dotnet publish (Join-Path $root "src\Nova.App") -c Release -r win-x64 --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { throw "Publishing failed." }

$size = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Published to {0} ({1:N0} MB)." -f $out, $size)
Write-Host "Install it for your account with: .\scripts\install.ps1"
