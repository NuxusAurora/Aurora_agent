param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference='Stop'
# Keep fixture projects outside the executable directory protected by native tools.
$testParent=[IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'AuroraControlApiValidation'))
$testRoot=Join-Path $testParent ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force|Out-Null
New-Item -ItemType Directory -Path $EvidenceDirectory -Force|Out-Null
$success=$false
try {
    & (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $testRoot
    foreach($mode in @('control-api','approval','project','mode','result-links','mode-introduction','quick-update','more-functions')) {
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $output=Join-Path $testRoot $mode
        $process=Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke',('"'+$output+'"')) -WindowStyle Hidden -PassThru
        if(-not $process.WaitForExit(120000)) {
            $process.Kill();$process.WaitForExit()
            throw ('Candidate check timed out: '+$mode)
        }
        if($process.ExitCode -ne 0){throw ('Candidate check failed: '+$mode+'; see '+$output)}
        [IO.File]::WriteAllText((Join-Path $testRoot ($mode+'-timing.json')),(@{stage=$mode;seconds=$watch.Elapsed.TotalSeconds;success=$true}|ConvertTo-Json))
    }
    $success=$true
} finally {
    Copy-Item -Path (Join-Path $testRoot '*') -Destination $EvidenceDirectory -Recurse -Force
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'control-api-validation.json'),(@{success=$success;fixture_root=$testRoot}|ConvertTo-Json))
    $resolved=[IO.Path]::GetFullPath($testRoot)
    if(-not $resolved.StartsWith($testParent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or
        (Get-Item -LiteralPath $testParent).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        @(Get-ChildItem -LiteralPath $resolved -Recurse -Force|Where-Object{$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Unsafe fixture cleanup path.'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
