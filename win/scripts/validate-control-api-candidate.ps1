param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
# Keep fixture projects outside the executable directory protected by native tools.
$testParent=[IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'AuroraControlApiValidation'))
$testRoot=Join-Path $testParent ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force|Out-Null
New-Item -ItemType Directory -Path $EvidenceDirectory -Force|Out-Null
$success=$false
try {
    & (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $testRoot
    foreach($mode in @('control-api','approval','project','mode','result-links','mode-introduction','quick-update','update')) {
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $output=Join-Path $testRoot $mode
        New-Item -ItemType Directory -Path $output -Force|Out-Null
        if($mode -in @('quick-update','update')) {
            Copy-Item -LiteralPath $Executable -Destination (Join-Path $output 'download-fixture.exe')
        }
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
    # Download/install fixtures are copies of this candidate, not user data.
    # Preserve their hashes, without retaining redundant executable payloads.
    $payloads=@(Get-ChildItem -LiteralPath $testRoot -Recurse -File -Filter '*.exe'|ForEach-Object{
        @{path=$_.FullName.Substring($testRoot.Length+1);length=$_.Length;sha256=(Get-CandidateFileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    [IO.File]::WriteAllText((Join-Path $testRoot 'payload-fixtures.json'),(ConvertTo-Json -InputObject $payloads))
    Get-ChildItem -LiteralPath $testRoot -Recurse -File -Filter '*.exe'|ForEach-Object{Remove-Item -LiteralPath $_.FullName}
    Copy-Item -Path (Join-Path $testRoot '*') -Destination $EvidenceDirectory -Recurse -Force
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'control-api-validation.json'),(@{success=$success;fixture_root=$testRoot}|ConvertTo-Json))
    $resolved=[IO.Path]::GetFullPath($testRoot)
    if(-not $resolved.StartsWith($testParent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or
        (Get-Item -LiteralPath $testParent).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        @(Get-ChildItem -LiteralPath $resolved -Recurse -Force|Where-Object{$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Unsafe fixture cleanup path.'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
