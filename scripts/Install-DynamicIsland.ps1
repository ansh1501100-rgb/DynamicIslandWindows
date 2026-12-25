param(
    [string]$SourceDir = "$PSScriptRoot\..\dist\win-x64",
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\DynamicIslandWindows",
    [switch]$EnableStartup
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path "$SourceDir\DynamicIsland.App.exe")) {
    throw "Published binary not found at '$SourceDir\DynamicIsland.App.exe'. Run dotnet publish first."
}

Get-Process -Name "DynamicIsland.App" -ErrorAction SilentlyContinue | Stop-Process -Force

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path "$SourceDir\*" -Destination $InstallDir -Recurse -Force

$exePath = Join-Path $InstallDir "DynamicIsland.App.exe"
$startMenuDir = Join-Path ([Environment]::GetFolderPath("StartMenu")) "Programs"
$shortcutPath = Join-Path $startMenuDir "Dynamic Island.lnk"

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $InstallDir
$shortcut.IconLocation = Join-Path $InstallDir "Assets\DynamicIsland.ico"
$shortcut.Description = "Dynamic Island for Windows"
$shortcut.Save()

if ($EnableStartup) {
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    Set-ItemProperty -Path $runKey -Name "DynamicIslandWindows" -Value "`"$exePath`" --minimized"
}

Write-Output "Installed DynamicIslandWindows to: $InstallDir"
Write-Output "Start Menu shortcut created at: $shortcutPath"
