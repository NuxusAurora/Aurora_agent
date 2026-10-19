param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('light-only','control-api','quick-update','task-duration','more-functions','typing','startup','approval','token-reminder')) {
    $output = Join-Path $EvidenceDirectory $mode
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $fixture = Join-Path $output 'download-fixture.exe'
    if ($mode -in @('quick-update','more-functions')) { Copy-Item -LiteralPath $Executable -Destination $fixture }
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) {
        $process.Kill(); $process.WaitForExit()
        throw ('Candidate check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0) { throw ('Candidate check failed: '+$mode) }
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture }
}
