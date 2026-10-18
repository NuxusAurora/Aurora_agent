param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('approval','control-api','thinking-throttle','typing-motion','input')) {
    $output = Join-Path $EvidenceDirectory $mode
    # ToolPaths protects the running program directory. External-read fixtures
    # must live outside that directory, then copy only evidence back to it.
    $fixtureParent = [IO.Path]::GetFullPath((Join-Path $env:TEMP 'AuroraCandidateChecks'))
    $fixture = [IO.Path]::GetFullPath((Join-Path $fixtureParent ([Guid]::NewGuid().ToString('N'))))
    if (-not $fixture.StartsWith($fixtureParent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid fixture path.' }
    New-Item -ItemType Directory -Path $fixture -Force | Out-Null
    try {
        $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$fixture+'"')) -WindowStyle Hidden -PassThru
        if (-not $process.WaitForExit(90000)) {
            $process.Kill(); $process.WaitForExit()
            throw ('Permission/throttle check timed out: '+$mode)
        }
        New-Item -ItemType Directory -Path $output -Force | Out-Null
        Get-ChildItem -LiteralPath $fixture -File | Where-Object { $_.Extension -in '.json','.log','.png','.txt' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $output }
        if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $fixture 'error.txt'))) { throw ('Permission/throttle check failed: '+$mode) }
    } finally {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
