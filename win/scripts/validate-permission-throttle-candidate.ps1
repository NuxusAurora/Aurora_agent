param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
foreach ($mode in @('approval','control-api','thinking-throttle','typing-motion','input')) {
    $output = Join-Path $EvidenceDirectory $mode
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(90000)) {
        $process.Kill(); $process.WaitForExit()
        throw ('Permission/throttle check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $output 'error.txt'))) { throw ('Permission/throttle check failed: '+$mode) }
}
