param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'validate-client-candidate.ps1') -Executable $Executable -EvidenceDirectory $EvidenceDirectory
$testParent = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'AuroraApprovalValidation'))
$testRoot = Join-Path $testParent ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
try {
foreach ($mode in @('approval','streaming-steering','control-api')) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $output = Join-Path $testRoot $mode
    $process = Start-Process -FilePath $Executable -ArgumentList @('--'+$mode+'-smoke', ('"'+$output+'"')) -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(120000)) {
        $process.Kill(); $process.WaitForExit()
        throw ('Candidate check timed out: '+$mode)
    }
    if ($process.ExitCode -ne 0) { throw ('Candidate check failed: '+$mode+'; see '+$output) }
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory ($mode+'-timing.json')), (@{stage=$mode; seconds=$watch.Elapsed.TotalSeconds; success=$true} | ConvertTo-Json))
}
} finally {
    Copy-Item -Path (Join-Path $testRoot '*') -Destination $EvidenceDirectory -Recurse -Force
    $resolved = [IO.Path]::GetFullPath($testRoot)
    if (-not $resolved.StartsWith($testParent+[IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        (Get-Item -LiteralPath $testParent).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint -or
        @(Get-ChildItem -LiteralPath $resolved -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) { throw 'Unsafe fixture cleanup path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
