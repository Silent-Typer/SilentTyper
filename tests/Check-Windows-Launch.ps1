[CmdletBinding()]
param([Parameter(Mandatory)][string]$Archive)
$ErrorActionPreference = 'Stop'
$zip = (Resolve-Path -LiteralPath $Archive).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("SilentTyper-smoke-" + [Guid]::NewGuid())
$process = $null
$previous = $env:SILENTTYPER_DATA_DIRECTORY
try {
    New-Item -ItemType Directory -Path $work | Out-Null
    Expand-Archive -LiteralPath $zip -DestinationPath $work
    $exe = Join-Path $work 'SilentTyper/SilentTyper.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Package is missing SilentTyper.exe.' }
    $env:SILENTTYPER_DATA_DIRECTORY = Join-Path $work 'settings'
    $process = Start-Process -FilePath $exe -ArgumentList '--allow-multiple' -WorkingDirectory (Split-Path -Parent $exe) -WindowStyle Hidden -PassThru
    if ($process.WaitForExit(5000)) { throw "Packaged app exited during startup: $($process.ExitCode)" }
    $diag = Join-Path $env:SILENTTYPER_DATA_DIRECTORY 'logs/diagnostic.log'
    if (!(Test-Path -LiteralPath $diag)) { throw 'App stayed running but did not log initialization.' }
    Write-Host 'PASS: extracted Windows package initialized and stayed running for five seconds.'
}
finally {
    if ($null -ne $process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
    $env:SILENTTYPER_DATA_DIRECTORY = $previous
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    if ((Split-Path -Parent ([IO.Path]::GetFullPath($work))) -eq $temp -and
        (Split-Path -Leaf $work) -match '^SilentTyper-smoke-[0-9a-f-]+$' -and (Test-Path -LiteralPath $work)) {
        Remove-Item -LiteralPath $work -Recurse
    }
}
