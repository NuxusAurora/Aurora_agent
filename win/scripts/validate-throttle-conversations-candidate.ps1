param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
foreach ($mode in @('thinking-throttle','project','typing','input')) {
    $output = Join-Path $EvidenceDirectory $mode
    $fixtureParent = [IO.Path]::GetFullPath((Join-Path $env:TEMP 'AuroraThrottleConversationChecks'))
    $fixture = [IO.Path]::GetFullPath((Join-Path $fixtureParent ([Guid]::NewGuid().ToString('N'))))
    if (-not $fixture.StartsWith($fixtureParent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid fixture path.' }
    New-Item -ItemType Directory -Path $fixture -Force | Out-Null
    try {
        $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$fixture+'"')) -WindowStyle Hidden -PassThru
        if (-not $process.WaitForExit(90000)) { $process.Kill(); $process.WaitForExit(); throw ('Throttle/conversation check timed out: '+$mode) }
        New-Item -ItemType Directory -Path $output -Force | Out-Null
        Get-ChildItem -LiteralPath $fixture -File | Where-Object { $_.Extension -in '.json','.log','.png','.txt','.wav' } | Copy-Item -Destination $output
        if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $fixture 'error.txt'))) { throw ('Throttle/conversation check failed: '+$mode) }
        $expected = switch ($mode) { 'project' {'project-checks.json'} 'typing' {'typing-smoke.json'} 'input' {'input-smoke.json'} default {'checks.json'} }
        $resultPath = Join-Path $fixture $expected
        if (-not (Test-Path -LiteralPath $resultPath -PathType Leaf)) { throw ('No result: '+$mode) }
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
        if (($expected -eq 'checks.json' -and @($result).Count -eq 0) -or ($expected -ne 'checks.json' -and $result.passed -ne $true)) { throw ('No passing evidence: '+$mode) }
        Write-Host ($mode+' passed')
    } finally {
        if (-not ([IO.Path]::GetFullPath($fixture)).StartsWith($fixtureParent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid cleanup path.' }
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
