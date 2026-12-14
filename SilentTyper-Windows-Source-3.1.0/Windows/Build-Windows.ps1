# Builds the Windows version of SilentTyper.
# Run from PowerShell:   .\Build-Windows.ps1
# Result:                ..\Finished-Apps\Windows\Glacier-3.1.0\SilentTyper.exe  (+ a .zip to share)
[CmdletBinding()]
param(
    [string]$Version = "3.1.0",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$root = Split-Path -Parent $here
$localDotnet = Join-Path $root ".dotnet\dotnet.exe"
if (!(Test-Path -LiteralPath $localDotnet)) {
    $localDotnet = Join-Path $root "..\..\.dotnet\dotnet.exe"
}
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { "dotnet" }
$outRoot = Join-Path $root "Finished-Apps\Windows"
$appFolder = Join-Path $outRoot "Glacier-$Version"
$zipPath = Join-Path $outRoot "SilentTyper-Glacier-Windows-$Version.zip"

$env:DOTNET_CLI_HOME = Join-Path $root ".cli-home"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:AVALONIA_TELEMETRY_OPTOUT = "1"

function Invoke-DotNet {
    & $dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed (exit code $LASTEXITCODE)." }
}

Write-Host "1/3  Restoring packages..." -ForegroundColor Cyan
Invoke-DotNet restore (Join-Path $here "SilentTyper.sln") --locked-mode -p:NuGetAudit=false

if (-not $SkipTests) {
    Write-Host "2/3  Running tests..." -ForegroundColor Cyan
    foreach ($test in @("SilentTyper.Core.Tests", "SilentTyper.Platform.Windows.Tests")) {
        Invoke-DotNet test (Join-Path $here "tests\$test") --no-restore -c Release --nologo
    }
}

Write-Host "3/3  Building the app..." -ForegroundColor Cyan
if (Get-Process SilentTyper -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $appFolder "SilentTyper.exe") }) {
    throw "Close Glacier before rebuilding to avoid interrupting a typing session."
}

Invoke-DotNet publish (Join-Path $here "src\Shared-UI\SilentTyper.App.csproj") `
    --no-restore -c Release `
    --framework net10.0-windows10.0.19041.0 --runtime win-x64 --self-contained true `
    --output $appFolder `
    "-p:Version=$Version" "-p:DebugType=none" "-p:DebugSymbols=false"

Copy-Item -LiteralPath (Join-Path $here "docs\HOW-TO-USE.txt") -Destination (Join-Path $appFolder "HOW-TO-USE.txt")
Copy-Item -LiteralPath (Join-Path $here "src\Shared-UI\Assets\Geist\Geist-OFL.txt") -Destination $appFolder
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = Join-Path $outRoot ("Glacier-" + [Guid]::NewGuid() + ".zip")
[IO.Compression.ZipFile]::CreateFromDirectory($appFolder, $archive, [IO.Compression.CompressionLevel]::Optimal, $true)
Move-Item -LiteralPath $archive -Destination $zipPath -Force

Write-Host ""
Write-Host "Done!" -ForegroundColor Green
Write-Host "  Run it:    $appFolder\SilentTyper.exe"
Write-Host "  Share it:  $zipPath"
