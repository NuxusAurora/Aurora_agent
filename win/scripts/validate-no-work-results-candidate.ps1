param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
& powershell.exe -NoProfile -File (Join-Path $PSScriptRoot 'validate-project-motion-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
if($LASTEXITCODE){throw 'Baseline and project/window validation failed.'}
$output=Join-Path $EvidenceDirectory 'more-functions'
New-Item -ItemType Directory -Path $output -Force | Out-Null
Copy-Item -LiteralPath $Executable -Destination (Join-Path $output 'download-fixture.exe')
$process=Start-Process -FilePath $Executable -ArgumentList @('--more-functions-smoke',('"'+$output+'"')) -WindowStyle Hidden -PassThru
try {
    if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw 'Menu validation timed out.'}
    if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $output 'error.txt')) -or -not(Test-Path -LiteralPath (Join-Path $output 'checks.json'))){throw 'Menu validation failed.'}
} finally {$process.Dispose()}
