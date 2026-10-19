param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
# Native fixture workspaces must sit outside the protected executable directory.
# The API validator already owns that isolated lifetime and copies back its results.
& (Join-Path $PSScriptRoot 'validate-control-api-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('task-duration','typing','startup','token-reminder')) {
    $output = Join-Path $EvidenceDirectory $mode
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) {
        $process.Kill(); $process.WaitForExit()
        throw ('Candidate check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0) { throw ('Candidate check failed: '+$mode) }
}
