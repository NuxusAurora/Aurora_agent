param([Parameter(Mandatory)][string]$Executable, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../scripts/candidate-common.ps1')
$root = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $root) { throw 'Use a fresh isolated check directory.' }
$package = Join-Path $root 'package'
New-Item -ItemType Directory -Path $package -Force | Out-Null
$copied = Join-Path $package 'Aurora.exe'
Copy-Item -LiteralPath $Executable -Destination $copied
if ((Get-CandidateFileHash $copied).Hash -ne (Get-CandidateFileHash $Executable).Hash) { throw 'Fixture copy mismatch.' }
$results = @()
foreach ($mode in @('no-source','multiple-sources')) {
    $working = $root
    $expectedRoots = 0
    if ($mode -eq 'multiple-sources') {
        $working = Join-Path $root 'second-checkout'
        foreach ($checkout in @($package,$working)) {
            $marker = Join-Path $checkout 'src/ClearDesk.Desktop'
            New-Item -ItemType Directory -Path $marker -Force | Out-Null
            [IO.File]::WriteAllText((Join-Path $marker 'ClearDesk.Desktop.csproj'), '<Project />')
        }
        $expectedRoots = 2
    }
    $evidence = Join-Path $root $mode
    $process = Start-Process -FilePath $copied -ArgumentList @('--native-tools-smoke', ('"'+$evidence+'"')) -WorkingDirectory $working -WindowStyle Hidden -PassThru
    try {
        if (-not $process.WaitForExit(60000)) { $process.Kill(); $process.WaitForExit(); throw 'Native probe timed out.' }
        if ($process.ExitCode -ne 0) { throw ('Native probe failed: '+$mode+'; see '+$evidence) }
    } finally { $process.Dispose() }
    $result = Get-Content -LiteralPath (Join-Path $evidence 'native-desktop.json') -Raw | ConvertFrom-Json
    if ($result.discovered_protected_roots -ne $expectedRoots -or $result.fixture_protected_roots -ne 2) { throw ('Unexpected source discovery: '+$mode) }
    foreach ($name in @('protected-one','protected-two')) {
        if (Test-Path -LiteralPath (Join-Path $evidence ($name+'/native-tools-must-not-write.txt'))) { throw 'Probe wrote protected fixture.' }
    }
    $results += @{mode=$mode; passed=$result.passed; discovered_roots=$result.discovered_protected_roots}
}
Write-CandidateJson (Join-Path $root 'package-checks.json') @{passed=$true; results=$results; sha256=(Get-CandidateFileHash $copied).Hash}
Write-Host 'Native package checks passed for zero and two discovered source roots.'
