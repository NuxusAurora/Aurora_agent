param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
# Baseline single-file regressions; add change-specific checks before approval.
foreach ($mode in @('native-tools','connection','message')) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $output = Join-Path $EvidenceDirectory $mode
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) {
        # Only the process created for this isolated check is stopped.
        $process.Kill(); $process.WaitForExit()
        throw ('Candidate check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0) { throw ('Candidate check failed: '+$mode) }
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory ($mode+'-timing.json')), (@{stage=$mode; seconds=$watch.Elapsed.TotalSeconds; success=$true} | ConvertTo-Json))
}
