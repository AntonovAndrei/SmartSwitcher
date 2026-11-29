$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$distDir = Join-Path $repoRoot "dist"
$distExe = Join-Path $distDir "SmartSwitcher.exe"

if (-not (Test-Path $distExe)) {
    throw "Self-contained dist build not found at $distExe. Run 'dotnet publish' first."
}

$installDir = Join-Path $env:LOCALAPPDATA "Programs\SmartSwitcher"
$installedExe = Join-Path $installDir "SmartSwitcher.exe"
$iconPath = Join-Path $installDir "Resources\app.ico"
$startMenuShortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\SmartSwitcher.lnk"
$appDataDir = Join-Path $env:APPDATA "SmartSwitcher"
$settingsPath = Join-Path $appDataDir "settings.json"
$debugLogPath = Join-Path $appDataDir "debug.log"

Write-Host "1. Stopping running SmartSwitcher..." -ForegroundColor Cyan
Get-Process -Name "SmartSwitcher" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 600

Write-Host "2. Installing SmartSwitcher to $installDir..." -ForegroundColor Cyan
if (-not (Test-Path $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
} else {
    Get-ChildItem -Path $installDir -Force | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}
Copy-Item -Path (Join-Path $distDir "*") -Destination $installDir -Recurse -Force

if (-not (Test-Path $installedExe)) {
    throw "Failed to copy executable to $installedExe"
}

Write-Host "3. Updating Start Menu shortcut..." -ForegroundColor Cyan
$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($startMenuShortcut)
$shortcut.TargetPath = $installedExe
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = "SmartSwitcher — умный переключатель раскладки"
if (Test-Path $iconPath) {
    $shortcut.IconLocation = "$iconPath,0"
}
$shortcut.Save()

Write-Host "4. Configuring Windows Registry autostart..." -ForegroundColor Cyan
$runKeyPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (-not (Test-Path $runKeyPath)) {
    New-Item -Path $runKeyPath -Force | Out-Null
}
Set-ItemProperty -Path $runKeyPath -Name "SmartSwitcher" -Value "`"$installedExe`" --minimized"

Write-Host "5. Preparing SmartSwitcher settings (AutoStartWithWindows & StartMinimizedToTray)..." -ForegroundColor Cyan
if (-not (Test-Path $appDataDir)) {
    New-Item -ItemType Directory -Path $appDataDir -Force | Out-Null
}
if (Test-Path $settingsPath) {
    $rawJson = [System.IO.File]::ReadAllText($settingsPath, [System.Text.Encoding]::UTF8)
    $settingsObj = $rawJson | ConvertFrom-Json
    $settingsObj | Add-Member -NotePropertyName "AutoStartWithWindows" -NotePropertyValue $true -Force
    $settingsObj | Add-Member -NotePropertyName "StartMinimizedToTray" -NotePropertyValue $true -Force
    $updatedJson = $settingsObj | ConvertTo-Json -Depth 10
    [System.IO.File]::WriteAllText($settingsPath, $updatedJson, [System.Text.UTF8Encoding]::new($false))
}

Write-Host "6. Starting installed SmartSwitcher..." -ForegroundColor Cyan
Remove-Item $debugLogPath -Force -ErrorAction SilentlyContinue
$launchRes = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
    CommandLine = "`"$installedExe`" --minimized"
    CurrentDirectory = $installDir
}
if ($launchRes.ReturnValue -ne 0) {
    Start-Process -FilePath $installedExe -ArgumentList "--minimized" -WorkingDirectory $installDir
}

$ready = $false
for ($i = 0; $i -lt 120; $i++) {
    Start-Sleep -Milliseconds 250
    if ((Test-Path $debugLogPath) -and ((Get-Content $debugLogPath -Raw) -match "TrayIconService initialized")) {
        $ready = $true
        break
    }
}
if (-not $ready) {
    throw "Installed SmartSwitcher.exe did not finish initializing within 30s"
}

Write-Host "SmartSwitcher installation complete!" -ForegroundColor Green
Get-Content $debugLogPath
