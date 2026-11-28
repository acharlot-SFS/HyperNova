# Removes the installed app. Your settings, history and the downloaded models are kept
# unless you pass -RemoveData.
[CmdletBinding()]
param([switch]$RemoveData)

$ErrorActionPreference = "Stop"
if (Get-Process -Name Nova -ErrorAction SilentlyContinue) { throw "Nova is running. Quit it from the notification area, then run this again." }

$paths = @(
    (Join-Path $env:LOCALAPPDATA "Programs\NovaVoice"),
    (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Nova.lnk")
)
if ($RemoveData) {
    $paths += (Join-Path $env:APPDATA "NovaVoice")
    $paths += (Join-Path $env:LOCALAPPDATA "NovaVoice")
}

foreach ($path in $paths) {
    if (Test-Path -LiteralPath $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
        Write-Host "Removed $path"
    }
}
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name NovaVoice -ErrorAction SilentlyContinue
Write-Host "Done."
