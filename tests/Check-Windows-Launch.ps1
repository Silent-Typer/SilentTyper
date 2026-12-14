[CmdletBinding()]
param([Parameter(Mandatory)][string]$Archive)
$ErrorActionPreference = 'Stop'
$zip = (Resolve-Path -LiteralPath $Archive).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("SilentTyper-smoke-" + [Guid]::NewGuid())
$process = $null
$previousTest = $env:SILENTTYPER_LAUNCH_TEST
$previous = $env:SILENTTYPER_DATA_DIRECTORY
try {
    New-Item -ItemType Directory -Path $work | Out-Null
    Expand-Archive -LiteralPath $zip -DestinationPath $work
    $exe = Join-Path $work 'SilentTyper/SilentTyper.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Package is missing SilentTyper.exe.' }
    $env:SILENTTYPER_DATA_DIRECTORY = Join-Path $work 'settings'
    $env:SILENTTYPER_LAUNCH_TEST = '1'
    $process = Start-Process -FilePath $exe -ArgumentList '--allow-multiple' -WorkingDirectory (Split-Path -Parent $exe) -WindowStyle Hidden -PassThru
    $diag = Join-Path $env:SILENTTYPER_DATA_DIRECTORY 'logs/diagnostic.log'
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        if ($process.WaitForExit(250)) { throw "Startup failed with exit code $($process.ExitCode)" }
        if ((Test-Path -LiteralPath $diag) -and (Select-String -SimpleMatch 'Main window opened' -LiteralPath $diag -Quiet)) { break }
        if ([DateTime]::UtcNow -ge $deadline) { throw 'Main window did not open within 30 seconds.' }
    } while ($true)
    if ($process.WaitForExit(5000)) { throw "App exited after opening with exit code $($process.ExitCode)" }
    Write-Host 'PASS: extracted Windows package initialized and stayed running for five seconds.'
}
finally {
    if ($null -ne $process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
    $env:SILENTTYPER_LAUNCH_TEST = $previousTest
    $env:SILENTTYPER_DATA_DIRECTORY = $previous
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if ((Split-Path -Parent ([IO.Path]::GetFullPath($work))) -eq $temp -and
        (Split-Path -Leaf $work) -match '^SilentTyper-smoke-[0-9a-f-]+$' -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse
    }
}
