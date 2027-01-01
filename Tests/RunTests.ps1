$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($test in 'ReleaseCheckerTest', 'SettingsTest', 'FilterTest', 'InfusionTest', 'RitualTest', 'ExpeditionTest') {
        Write-Host "Running $test"
        $options = @{ $test = $true }
        .\Build.ps1 @options
        & ".\Tests\$test.exe"
        if ($LASTEXITCODE -ne 0) { throw "$test failed" }
    }
    .\Tests\SettingsTest.exe --render-test
    if ($LASTEXITCODE -ne 0) { throw 'Overlay rendering test failed' }
    .\Tests\ExpeditionTest.exe --idle
    if ($LASTEXITCODE -ne 0) { throw 'Idle market traffic test failed' }
    # Compile the interactive keyboard test, but never send keystrokes in CI.
    .\Build.ps1 -SellerKeyboardTest
} finally {
    Pop-Location
}
