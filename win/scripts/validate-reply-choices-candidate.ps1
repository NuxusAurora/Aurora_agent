param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('input', 'light-only')) {
    $output = Join-Path $EvidenceDirectory $mode
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) {
        $process.Kill(); $process.WaitForExit()
        throw ('Reply choice check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0) { throw ('Reply choice check failed: '+$mode) }
}
