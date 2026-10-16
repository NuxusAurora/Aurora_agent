param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
& powershell.exe -NoProfile -File (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
if($LASTEXITCODE){throw 'Client baseline checks failed.'}
$output=Join-Path $EvidenceDirectory 'result-links'
$process=Start-Process -FilePath $Executable -ArgumentList @('--result-links-smoke',('"'+$output+'"')) -WindowStyle Hidden -PassThru
try {
    if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw 'Result links validation timed out.'}
    if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $output 'error.txt')) -or -not(Test-Path -LiteralPath (Join-Path $output 'checks.json'))){throw 'Result links validation failed.'}
} finally {$process.Dispose()}
