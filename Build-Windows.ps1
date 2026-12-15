# Builds the Windows version of SilentTyper.
# Run from PowerShell:   .\Build-Windows.ps1
# Result:                artifacts\<version>\SilentTyper\SilentTyper.exe  (+ a .zip to share)
[CmdletBinding()]
param(
    [string]$Version,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$root = $here
$expected = (Get-Content (Join-Path $here "VERSION") -Raw).Trim()
if (!$Version) { $Version = $expected }
if ($Version -ne $expected -or $Version -notmatch '^\d+\.\d+\.\d+$') { throw "Check VERSION" }
$release = Join-Path $root "artifacts\$Version"
$localDotnet = Join-Path $root ".dotnet\dotnet.exe"
if (!(Test-Path -LiteralPath $localDotnet)) {
    $localDotnet = Join-Path $here ".dotnet\dotnet.exe"
}
$dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { "dotnet" }
$outRoot = Join-Path $release "Downloads"
$appFolder = Join-Path $release "SilentTyper"
$zipPath = Join-Path $outRoot "SilentTyper-$Version-win-x64.zip"
if ((Test-Path -LiteralPath $zipPath) -or (Test-Path -LiteralPath $appFolder)) {
    throw "Version $Version already exists. Choose a new version."
}
New-Item -ItemType Directory -Path $outRoot -Force | Out-Null

$env:DOTNET_CLI_HOME = Join-Path $root ".cli-home"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:AVALONIA_TELEMETRY_OPTOUT = "1"

function Invoke-DotNet {
    & $dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed (exit code $LASTEXITCODE)." }
}

Write-Host "1/3  Restoring packages..." -ForegroundColor Cyan
Invoke-DotNet restore (Join-Path $here "SilentTyper.sln") --locked-mode

if (-not $SkipTests) {
    Write-Host "2/3  Running tests..." -ForegroundColor Cyan
    foreach ($test in @("SilentTyper.Core.Tests", "SilentTyper.Platform.Windows.Tests")) {
        Invoke-DotNet test (Join-Path $here "tests\$test") --no-restore -c Release --nologo
    }
}

Write-Host "3/3  Building the app..." -ForegroundColor Cyan
if (Get-Process SilentTyper -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $appFolder "SilentTyper.exe") }) {
    throw "Close SilentTyper before rebuilding to avoid interrupting a typing session."
}

Invoke-DotNet publish (Join-Path $here "src\Shared-UI\SilentTyper.App.csproj") `
    --no-restore -c Release `
    --framework net10.0-windows10.0.19041.0 --runtime win-x64 --self-contained true `
    --output $appFolder `
    "-p:Version=$Version" "-p:DebugType=none" "-p:DebugSymbols=false"

# Native dependencies include optional symbol files even with DebugSymbols disabled.
Get-ChildItem -LiteralPath $appFolder -Filter '*.pdb' -File | Remove-Item

$guide = Get-Content -LiteralPath (Join-Path $here "docs\HOW-TO-USE.txt") -Raw -Encoding UTF8
$guide = $guide -replace '^SilentTyper [0-9.]+ ', "SilentTyper $Version " -replace 'the [0-9.]+ Mac ZIP', "the $Version Mac ZIP"
[IO.File]::WriteAllText((Join-Path $appFolder "HOW-TO-USE.txt"), $guide)
Copy-Item -LiteralPath (Join-Path $here "src\Shared-UI\Assets\Geist\Geist-OFL.txt") -Destination $appFolder
Copy-Item -LiteralPath (Join-Path $here "src\Shared-UI\Assets\Fonts\OFL.txt") -Destination (Join-Path $appFolder "JetBrainsMono-OFL.txt")
Set-Content (Join-Path $appFolder 'SilentTyper.version') $Version -Encoding ascii
python (Join-Path $here 'tools/update_package.py') $appFolder win-x64
if ($LASTEXITCODE) { throw "Update packaging failed" }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = Join-Path $outRoot ("Glacier-" + [Guid]::NewGuid() + ".zip")
[IO.Compression.ZipFile]::CreateFromDirectory($appFolder, $archive, [IO.Compression.CompressionLevel]::Optimal, $true)
Move-Item -LiteralPath $archive -Destination $zipPath

Write-Host ""
Write-Host "Done!" -ForegroundColor Green
Write-Host "  Run it:    $appFolder\SilentTyper.exe"
Write-Host "  Share it:  $zipPath"
