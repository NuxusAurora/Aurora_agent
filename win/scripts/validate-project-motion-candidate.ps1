param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
if($LASTEXITCODE){throw 'Baseline validation failed.'}
foreach($mode in @('project','work')) {
    $output=Join-Path $EvidenceDirectory $mode
    $process=Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke',('"'+$output+'"')) -WindowStyle Hidden -PassThru
    try {
        if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw ('Validation timed out: '+$mode)}
        $checks=Join-Path $output (@{project='project-checks.json';work='work-ui.json'}[$mode])
        if($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $checks)){throw ('Validation failed: '+$mode)}
        if(-not (Get-Content -LiteralPath $checks -Raw | ConvertFrom-Json).passed){throw ('Checks failed: '+$mode)}
    } finally {$process.Dispose()}
}
