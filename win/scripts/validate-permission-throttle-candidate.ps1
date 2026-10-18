param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('approval','control-api','thinking-throttle','project','typing','input')) {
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
            New-Item -ItemType Directory -Path $output -Force | Out-Null
            Get-ChildItem -LiteralPath $fixture -File | Where-Object { $_.Extension -in '.json','.log','.png','.txt','.wav' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $output }
            throw ('Permission/throttle check timed out: '+$mode)
        }
        New-Item -ItemType Directory -Path $output -Force | Out-Null
        Get-ChildItem -LiteralPath $fixture -File | Where-Object { $_.Extension -in '.json','.log','.png','.txt','.wav' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $output }
        if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $fixture 'error.txt'))) { throw ('Permission/throttle check failed: '+$mode) }
        $expected = switch ($mode) { 'typing' {'typing-smoke.json'} 'input' {'input-smoke.json'} 'project' {'project-checks.json'} default {'checks.json'} }
        if (-not (Test-Path -LiteralPath (Join-Path $fixture $expected) -PathType Leaf)) { throw ('Check produced no result: '+$mode) }
        $result = Get-Content -LiteralPath (Join-Path $fixture $expected) -Raw | ConvertFrom-Json
        if (($expected -eq 'checks.json' -and @($result).Count -eq 0) -or ($expected -ne 'checks.json' -and $result.passed -ne $true)) { throw ('Check produced no passing evidence: '+$mode) }
    } finally {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
