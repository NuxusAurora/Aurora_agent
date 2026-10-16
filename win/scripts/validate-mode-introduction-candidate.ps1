param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
if($LASTEXITCODE){throw 'Baseline validation failed.'}
foreach($mode in @('mode-introduction','mode','startup')) {
    $resultFile=@{'mode-introduction'='checks.json';'mode'='mode-checks.json';'startup'='startup.json'}[$mode]
    $output=Join-Path $EvidenceDirectory $mode
    $process=Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke',('"'+$output+'"')) -WindowStyle Hidden -PassThru
    try {
        if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw ('Validation timed out: '+$mode)}
        if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $output 'error.txt')) -or -not (Test-Path -LiteralPath (Join-Path $output $resultFile))){throw ('Validation failed: '+$mode)}
    } finally {$process.Dispose()}
}
