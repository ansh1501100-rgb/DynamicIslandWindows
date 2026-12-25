param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\DynamicIslandWindows",
    [switch]$RemoveUserData
)

$ErrorActionPreference = "Stop"

Get-Process -Name "DynamicIsland.App" -ErrorAction SilentlyContinue | Stop-Process -Force

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Test-Path $runKey) {
    Remove-ItemProperty -Path $runKey -Name "DynamicIslandWindows" -ErrorAction SilentlyContinue
}

$startMenuDir = Join-Path ([Environment]::GetFolderPath("StartMenu")) "Programs"
$shortcutPath = Join-Path $startMenuDir "Dynamic Island.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
}

if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
}

if ($RemoveUserData) {
    $userDataDir = "$env:LOCALAPPDATA\DynamicIslandWindows"
    if (Test-Path $userDataDir) {
        Remove-Item $userDataDir -Recurse -Force
    }
}

Write-Output "DynamicIslandWindows uninstalled successfully."
