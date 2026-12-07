# Installs the published build for the current user (no administrator rights needed)
# and adds a Start menu entry. Run publish.ps1 first.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$source = Join-Path $root "dist\Nova"
$target = Join-Path $env:LOCALAPPDATA "Programs\HyperNova"
$shortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Nova.lnk"

if (-not (Test-Path (Join-Path $source "Nova.exe"))) { throw "Run .\scripts\publish.ps1 first." }
if (Get-Process -Name Nova -ErrorAction SilentlyContinue) { throw "Nova is running. Quit it from the notification area, then run this again." }

if (Test-Path $target) { Remove-Item -LiteralPath $target -Recurse -Force }
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item -Path (Join-Path $source "*") -Destination $target -Recurse

$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$link.TargetPath = Join-Path $target "Nova.exe"
$link.WorkingDirectory = $target
$link.Description = "Voice typing and voice commands"
$link.Save()

Write-Host "Installed to $target. Open Nova from the Start menu."

# Smart App Control only runs programs it trusts, and a build made on this PC is unsigned.
$state = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy" -ErrorAction SilentlyContinue).VerifiedAndReputablePolicyState
if ($state -eq 1) {
    Write-Warning "Smart App Control is on. Windows may refuse to start this unsigned build; see 'Smart App Control' in README.md."
}
