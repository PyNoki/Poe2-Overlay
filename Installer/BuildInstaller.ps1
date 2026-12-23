param([string]$CompilerPath)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'Poe2Overlay.exe'
$setup = Join-Path $root 'dist\Poe2Overlay-Setup.exe'
if (!(Test-Path -LiteralPath $app -PathType Leaf)) {
    throw 'Run .\Build.ps1 to build Poe2Overlay.exe before packaging.'
}

if (!$CompilerPath) {
    $CompilerPath = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty Source
}
if (!$CompilerPath) {
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, "$env:LOCALAPPDATA\Programs")) {
        if (!$base) { continue }
        $candidate = Join-Path $base 'Inno Setup 6\ISCC.exe'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $CompilerPath = $candidate
            break
        }
    }
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'Install Inno Setup 6.3 or later, or specify -CompilerPath with the path to ISCC.exe.'
}

& $CompilerPath (Join-Path $PSScriptRoot 'Poe2Overlay.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }
if (!(Test-Path -LiteralPath $setup -PathType Leaf)) {
    throw "Setup executable missing after compilation: $setup"
}
Write-Host "Built $setup"
