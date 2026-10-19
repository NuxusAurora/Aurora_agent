param([Parameter(Mandatory)][string]$Executable, [Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference = 'Stop'
foreach ($mode in @('task-duration','project','connection')) {
    $output = Join-Path $EvidenceDirectory $mode
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(90000)) { $process.Kill(); $process.WaitForExit(); throw ('Duration validation timed out: '+$mode) }
    if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $output 'error.txt'))) { throw ('Duration validation failed: '+$mode) }
    $name = if ($mode -eq 'project') {'project-checks.json'} elseif ($mode -eq 'connection') {'connection.json'} else {'checks.json'}
    $result = Get-Content -LiteralPath (Join-Path $output $name) -Raw | ConvertFrom-Json
    if (($mode -eq 'connection' -and $result.passed -le 0) -or ($mode -ne 'connection' -and $result.passed -ne $true)) { throw ('No passing duration evidence: '+$mode) }
    Write-Host ($mode+' passed')
}
