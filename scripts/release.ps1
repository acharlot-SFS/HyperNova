# Builds the one file a release offers: dist\release-<version>\Nova-Setup-<version>.exe, which installs
# or updates Nova when run, with its SHA-256 beside it.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src\Nova.App\Nova.App.csproj"
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version
$work = Join-Path $root "dist\release-$version"
if (Test-Path $work) { Remove-Item -LiteralPath $work -Recurse -Force }

# Paths on this computer are replaced, so none ends up inside what is published.
$common = @(
    $project, "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-t:Rebuild",
    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:DebugType=none",
    "-p:DebugSymbols=false", "-p:PathMap=$root=/src",
    "-p:CustomAfterMicrosoftCommonTargets=$(Join-Path $PSScriptRoot 'keep-llama.targets')"
)

# First the libraries that must sit beside Nova once installed, packed up.
$first = Join-Path $work "first"
dotnet publish @common -o $first
if ($LASTEXITCODE -ne 0) { throw "Publishing failed." }
$payload = Join-Path $work "payload"
New-Item -ItemType Directory -Force (Join-Path $payload "runtimes") | Out-Null
Copy-Item (Join-Path $first "runtimes\win-x64") (Join-Path $payload "runtimes") -Recurse
Copy-Item (Join-Path $first "LICENSE.txt"), (Join-Path $first "THIRD-PARTY-NOTICES.md") $payload
$zip = Join-Path $work "payload.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip)

# Then Nova again, carrying them.
$second = Join-Path $work "second"
dotnet publish @common -o $second "-p:NovaPayload=$zip" -p:EnableCompressionInSingleFile=true
if ($LASTEXITCODE -ne 0) { throw "Publishing failed." }

$setup = Join-Path $work "Nova-Setup-$version.exe"
Copy-Item (Join-Path $second "Nova.exe") $setup
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$setup.sha256" -Value "$hash  $(Split-Path $setup -Leaf)" -Encoding ascii
Write-Host "Release file: $setup"
Write-Host ("Size: {0:N0} MB" -f ((Get-Item $setup).Length / 1MB))
Write-Host "SHA-256: $hash"
