$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    foreach ($test in 'ReleaseCheckerTest', 'SettingsTest', 'FilterTest', 'InfusionTest', 'RitualTest', 'ExpeditionTest', 'CraftTest') {
        Write-Host "Running $test"
        $options = @{ $test = $true }
        .\Build.ps1 @options
        & ".\Tests\$test.exe"
        if ($LASTEXITCODE -ne 0) { throw "$test failed" }
    }
    foreach ($script in 'CraftTest', 'CraftImport', 'CraftVerification', 'CraftPrices', 'CraftBlockers', 'CraftDouble', 'CraftStrategy', 'CraftRecovery', 'CraftStarters', 'CraftProgress', 'CraftWorkshop', 'CraftProjectiles', 'CraftAmulet', 'CraftCycles') {
        node ".\Tests\$script.js"
        if ($LASTEXITCODE -ne 0) { throw "$script failed" }
    }
    .\Tests\ExpeditionTest.exe --idle
    if ($LASTEXITCODE -ne 0) { throw 'Idle market traffic test failed' }
    # Compile the interactive keyboard test, but never send keystrokes in CI.
    .\Build.ps1 -SellerKeyboardTest
} finally {
    Pop-Location
}
