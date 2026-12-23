$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_OS -ne 'Windows' -or
    $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This test requires a clean GitHub-hosted Windows runner.'
}

$root = Split-Path -Parent $PSScriptRoot
$setup = Join-Path $root 'dist\Poe2Overlay-Setup.exe'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Poe2Overlay'
$dataDir = Join-Path $env:LOCALAPPDATA 'Poe2Overlay'
$settings = Join-Path $dataDir 'settings.xml'
$startLink = Join-Path ([Environment]::GetFolderPath('Programs', 'DoNotVerify')) 'Poe2 Overlay.lnk'
$desktopLink = Join-Path ([Environment]::GetFolderPath('DesktopDirectory', 'DoNotVerify')) 'Poe2 Overlay.lnk'
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PyNoki.Poe2Overlay_is1'
foreach ($path in @($installDir, $dataDir, $startLink, $desktopLink, $registration)) {
    if (Test-Path -LiteralPath $path) { throw "Found existing overlay data at $path" }
}
if (Get-Process -Name Poe2Overlay, PoE2ShopDesk -ErrorAction SilentlyContinue) {
    throw 'An overlay instance is already running.'
}

function Invoke-OverlayInstaller([string]$Path) {
    $process = Start-Process -FilePath $Path -WindowStyle Hidden -Wait -PassThru -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
    if ($process.ExitCode -ne 0) { throw "$Path failed with exit code $($process.ExitCode)" }
}

function Assert-OverlayInstalled {
    foreach ($name in @('Poe2Overlay.exe', 'LICENSE')) {
        $expected = Get-FileHash -LiteralPath (Join-Path $root $name)
        $actual = Get-FileHash -LiteralPath (Join-Path $installDir $name)
        if ($actual.Hash -ne $expected.Hash) { throw "Installed $name does not match the build." }
    }
    if (!(Test-Path -LiteralPath $startLink)) { throw 'Missing Start menu shortcut.' }
    if (Test-Path -LiteralPath $desktopLink) { throw 'Unexpected desktop shortcut.' }
    if (!(Test-Path -LiteralPath $registration)) { throw 'Missing per-user uninstall registration.' }
}

Invoke-OverlayInstaller $setup
Assert-OverlayInstalled

New-Item -ItemType Directory -Path $dataDir | Out-Null
Set-Content -LiteralPath $settings -Value '<ShopSettings><League>Test</League><CheckForUpdates>false</CheckForUpdates><CloseToTray>false</CloseToTray></ShopSettings>'
$original = (Get-FileHash -LiteralPath $settings).Hash
Invoke-OverlayInstaller $setup
Assert-OverlayInstalled
if ((Get-FileHash -LiteralPath $settings).Hash -ne $original) { throw 'Upgrade changed settings.' }

# Simulate the old overlay taking time to leave the tray after starting Setup.
# Wait only for Setup itself, since its child overlay should remain running.
$instance = [Threading.Mutex]::new($false, 'Local\PoE2ShopDesk')
try {
    $upgrade = Start-Process -FilePath $setup -WindowStyle Hidden -PassThru -ArgumentList '/SP-', '/SILENT', '/NORESTART', '/SUPPRESSMSGBOXES', '/OVERLAYUPDATE=1'
    Start-Sleep -Seconds 2
    if ($upgrade.HasExited) { throw 'Setup did not wait for the overlay.' }
} finally {
    $instance.Dispose()
}
if (!$upgrade.WaitForExit(60000) -or $upgrade.ExitCode -ne 0) { throw 'In-app update failed.' }
Assert-OverlayInstalled
$deadline = [DateTime]::UtcNow.AddSeconds(30)
do {
    Start-Sleep -Milliseconds 250
    $overlay = Get-Process -Name Poe2Overlay -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq (Join-Path $installDir 'Poe2Overlay.exe') -and $_.MainWindowTitle -eq 'Poe2 Overlay' }
} until ($overlay -or [DateTime]::UtcNow -ge $deadline)
if (!$overlay -or !$overlay.CloseMainWindow() -or !$overlay.WaitForExit(15000)) {
    throw 'The updated overlay did not reopen and close normally.'
}
if ((Get-FileHash -LiteralPath $settings).Hash -ne $original) { throw 'In-app update changed settings.' }
Write-Host 'In-app update, restart and settings retention passed.'

Invoke-OverlayInstaller (Join-Path $installDir 'unins000.exe')
foreach ($path in @((Join-Path $installDir 'Poe2Overlay.exe'), (Join-Path $installDir 'LICENSE'), $startLink, $registration)) {
    if (Test-Path -LiteralPath $path) { throw "Uninstall left $path behind." }
}
if ((Get-FileHash -LiteralPath $settings).Hash -ne $original) { throw 'Uninstall changed settings.' }
Write-Host 'Install, upgrade, uninstall and settings retention passed.'
