param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
if($LASTEXITCODE){throw 'Baseline candidate validation failed.'}
$contracts=Join-Path $EvidenceDirectory 'delta-contracts'
& dotnet run --project (Join-Path $PSScriptRoot '../tests/Aurora.UpdateChecks/Aurora.UpdateChecks.csproj') -c Release --artifacts-path (Join-Path $EvidenceDirectory 'contract-build') -- $contracts $Executable
if($LASTEXITCODE){throw 'Delta/fallback contracts failed.'}
$menu=Join-Path $EvidenceDirectory 'more-functions'
New-Item -ItemType Directory -Path $menu -Force|Out-Null
Copy-Item -LiteralPath $Executable -Destination (Join-Path $menu 'download-fixture.exe')
$process=Start-Process -FilePath $Executable -ArgumentList @('--more-functions-smoke',('"'+$menu+'"')) -WindowStyle Hidden -PassThru
try {
    if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw 'Update menu validation timed out.'}
    if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $menu 'error.txt')) -or -not (Test-Path -LiteralPath (Join-Path $menu 'checks.json'))){throw 'Update menu validation failed.'}
} finally { $process.Dispose() }
$quick=Join-Path $EvidenceDirectory 'quick-update'
New-Item -ItemType Directory -Path $quick -Force|Out-Null
Copy-Item -LiteralPath $Executable -Destination (Join-Path $quick 'download-fixture.exe')
$process=Start-Process -FilePath $Executable -ArgumentList @('--quick-update-smoke',('"'+$quick+'"')) -WindowStyle Hidden -PassThru
try {
    if(-not $process.WaitForExit(120000)){$process.Kill();$process.WaitForExit();throw 'Quick update validation timed out.'}
    if($process.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $quick 'error.txt')) -or -not (Test-Path -LiteralPath (Join-Path $quick 'checks.json'))){throw 'Quick update validation failed.'}
} finally { $process.Dispose() }
