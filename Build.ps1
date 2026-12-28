param(
    [string]$Output,
    [switch]$SellerKeyboardTest,
    [switch]$InfusionTest,
    [switch]$ExpeditionTest,
    [switch]$RitualTest,
    [switch]$FilterTest,
    [switch]$ReleaseCheckerTest,
    [switch]$SettingsTest,
    [switch]$CraftTest
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$runtimeFacade = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$references = @('System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Xml.dll', 'System.Web.Extensions.dll',
    (Join-Path $framework 'WPF\WindowsBase.dll'), (Join-Path $framework 'WPF\PresentationCore.dll'),
    'System.Net.Http.dll', (Join-Path $framework 'System.Runtime.WindowsRuntime.dll'), $runtimeFacade)
foreach ($namespace in @('Foundation', 'Globalization', 'Graphics', 'Media', 'Storage')) {
    $references += Join-Path $metadata "Windows.$namespace.winmd"
}
$referenceArgs = $references | ForEach-Object { "/reference:$_" }

Push-Location -LiteralPath $PSScriptRoot
try {
    $tests = @($PSBoundParameters.Keys | Where-Object { $_ -like '*Test' -and $PSBoundParameters[$_] })
    if ($tests.Count -gt 1) { throw 'Choose a single test to build.' }
    $target = 'winexe'
    $sources = @(Get-ChildItem -LiteralPath src -File -Filter '*.cs' | Sort-Object Name | Select-Object -ExpandProperty FullName)
    $sources += 'src\LootFilter\FilterCatalog.cs', 'src\LootFilter\FilterController.cs', 'src\LootFilter\FilterModels.cs'
    $sources += Get-ChildItem -LiteralPath src\LootFilter -File -Filter 'Loot*.cs' | Sort-Object Name | Select-Object -ExpandProperty FullName
    $options = @()
    if ($tests.Count) {
        $test = $tests[0]
        if (!$Output) { $Output = "Tests\$test.exe" }
        if (!$SellerKeyboardTest) { $target = 'exe' }
        $options += "/main:$test"
        $sources += "Tests\$test.cs"
        if ($CraftTest) { $sources += 'Tests\CraftMarketCases.cs' }
        if ($ExpeditionTest) { $sources += 'Tests\TradeLimitsTest.cs', 'Tests\RuneshapeMarketTest.cs' }
        if ($RitualTest) {
            $sources += 'Tests\RitualGroupingTest.cs', 'Tests\RitualVisibilityTest.cs', 'Tests\RitualCopyTest.cs',
                'Tests\StashMarketTest.cs', 'Tests\SpecialStashTest.cs'
        }
        if ($SettingsTest) {
            $sources += 'Tests\DebugLogTest.cs', 'Tests\ScanShortcutTest.cs', 'Tests\SlotCopyTest.cs',
                'Tests\SellerKeyInputTest.cs', 'Tests\SellerRotationTest.cs',
                'Tests\TradeHudTest.cs', 'Tests\TradePreferencesTest.cs', 'Tests\TradeLinkTest.cs', 'Tests\TradeControlsTest.cs'
        }
        if ($InfusionTest) {
            $sources += 'Tests\FrenzyReaderTest.cs', 'Tests\RageReaderTest.cs', 'Tests\GloryReaderTest.cs',
                'Tests\ShroudReaderTest.cs', 'Tests\SandTimerTest.cs', 'Tests\TearReaderTest.cs',
                'Tests\TearDisplayTest.cs', 'Tests\TearOptionsTest.cs'
        }
        # Only the historical market-based generator depends on the price snapshots.
        if ($FilterTest) {
            $options += '/define:LOOT_FILTER'
            $sources += 'src\LootFilter\FilterBases.cs', 'src\LootFilter\FilterEngine.cs', 'src\LootFilter\FilterJackpot.cs',
                'Tests\LootRulesTest.cs', 'Tests\LootEditorTest.cs', 'Tests\LootReloadTest.cs', 'Tests\LootSamplesTest.cs',
                'Tests\LootLabelMatchTest.cs', 'Tests\LootScreenReaderTest.cs', 'Tests\LootSelectionTest.cs',
                'Tests\LootAlertFilesTest.cs', 'Tests\LootGearMatchTest.cs', 'Tests\LootPresetFileTest.cs',
                'Tests\LootPresetImportTest.cs', 'Tests\LootProfileFileTest.cs', 'Tests\LootBaseSnapshotTest.cs',
                'Tests\LootApplyConflictTest.cs', 'Tests\LootPresetBulkTest.cs', 'Tests\LootLevelUpgradeTest.cs'
        }
    } else {
        if (!$Output) { $Output = 'Poe2Overlay.exe' }
        $icon = Join-Path $PSScriptRoot '.build\Poe2Overlay.ico'
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($icon)) | Out-Null
        & .\Tools\NewOverlayIcon.ps1 -OutputPath $icon
        $options += "/win32icon:$icon"
    }
    foreach ($resource in @('Ritual.idx', 'FilterBases.tsv', 'GroundItems.tsv', 'CraftData.json')) {
        $options += "/resource:src\Resources\$resource,$resource"
    }
    foreach ($resource in @('planner.html', 'style.css', 'engine.js', 'import.js', 'guide.js', 'blockers.js', 'double.js', 'starters.js', 'recovery.js', 'currencyIcons.js', 'art.js', 'progress.js', 'dashboard.js', 'search.js', 'search.css', 'timeline.js', 'timeline.css', 'handoff.js', 'workshop.js', 'amulet.js', 'cycles.js')) {
        $options += "/resource:src\Crafting\$resource,$resource"
    }
    & (Join-Path $framework 'csc.exe') /nologo "/target:$target" /platform:x64 /optimize+ /warnaserror+ /codepage:65001 "/out:$Output" @referenceArgs @options @sources
    if ($LASTEXITCODE -ne 0) { throw "Poe2 Overlay build failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}
