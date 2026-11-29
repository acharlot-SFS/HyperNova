# Tests, then builds a self-contained copy of Nova in dist\Nova. With -Zip, also packs it for a release.
[CmdletBinding()]
param([switch]$SkipTests, [switch]$Zip)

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

# For a release: one file to attach, and a fingerprint people can check it against.
if ($Zip) {
    $version = ([xml](Get-Content (Join-Path $root "src\Nova.App\Nova.App.csproj") -Raw)).Project.PropertyGroup.Version
    $archive = Join-Path $root "dist\Nova-$version-win-x64.zip"
    Compress-Archive -Path (Join-Path $out "*") -DestinationPath $archive -Force
    $hash = (Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -Path "$archive.sha256" -Value "$hash  $(Split-Path $archive -Leaf)" -Encoding ascii
    Write-Host "Release file: $archive"
    Write-Host "SHA-256: $hash"
}
