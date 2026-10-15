param(
    [string]$OutputDirectory,
    [string]$ArtifactsPath
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectRoot 'artifacts\exe' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
$sourceRoot = Split-Path -Parent $projectRoot
if (-not $ArtifactsPath) {
    $repositoryIdentity = & git -C $sourceRoot rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE) { throw 'Cannot identify repository cache.' }
    $ArtifactsPath = Join-Path $env:LOCALAPPDATA ('AuroraBuildCache/' + (Get-TextDigest "$repositoryIdentity".ToLowerInvariant()) + '/release-win-x64-single')
}
$ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath)
$total = [Diagnostics.Stopwatch]::StartNew()
$cacheLock = $null; $outputLock = $null
if ($OutputDirectory -eq $ArtifactsPath -or $OutputDirectory.StartsWith($ArtifactsPath + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or $ArtifactsPath.StartsWith($OutputDirectory + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Output and cache must be separate directories.' }
try {
    $cacheLock = Open-CandidateLock $ArtifactsPath
    $outputLock = Open-CandidateLock $OutputDirectory
    $waitSeconds = $total.Elapsed.TotalSeconds
    $inputDigest = Get-PublishInputDigest $sourceRoot
    $application = Join-Path $OutputDirectory 'Aurora.exe'
    $receiptPath = Join-Path $OutputDirectory 'candidate.json'
    if (Test-Path -LiteralPath $receiptPath) {
        $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
        if ($receipt.schema -eq 1 -and $receipt.input_sha256 -eq $inputDigest -and (Test-Path -LiteralPath $application) -and (Get-CandidateFileHash -LiteralPath $application -Algorithm SHA256).Hash -eq $receipt.sha256) {
            Write-CandidateJson (Join-Path $OutputDirectory 'publish-timing.json') @{reused=$true; total_seconds=$total.Elapsed.TotalSeconds; lock_wait_seconds=$waitSeconds}
            Write-Host ('Candidate reused: {0:N2}s' -f $total.Elapsed.TotalSeconds)
            return
        }
    }
    foreach ($name in @('candidate.json','validated.json')) {
        $path = Join-Path $OutputDirectory $name
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    $build = [Diagnostics.Stopwatch]::StartNew()
    & dotnet publish (Join-Path $projectRoot 'src\ClearDesk.Desktop\ClearDesk.Desktop.csproj') `
        -c Release -r win-x64 --self-contained true --artifacts-path $ArtifactsPath `
        -o $OutputDirectory --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Aurora executable publishing failed.' }
    $application = Join-Path $OutputDirectory 'Aurora.exe'
    if (-not (Test-Path -LiteralPath $application -PathType Leaf)) { throw 'Aurora.exe was not produced.' }
    $build.Stop()
    if ((Get-PublishInputDigest $sourceRoot) -ne $inputDigest) { throw 'Build inputs changed; candidate is not approved for delivery.' }
    $commit = & git -C $sourceRoot rev-parse HEAD
    if ($LASTEXITCODE) { throw 'Cannot record source commit.' }
    Write-CandidateJson $receiptPath @{schema=1; source_commit="$commit"; input_sha256=$inputDigest; sha256=(Get-CandidateFileHash -LiteralPath $application -Algorithm SHA256).Hash; size=(Get-Item -LiteralPath $application).Length; utc=[DateTimeOffset]::UtcNow.ToString('o')}
    Write-CandidateJson (Join-Path $OutputDirectory 'publish-timing.json') @{reused=$false; lock_wait_seconds=$waitSeconds; build_seconds=$build.Elapsed.TotalSeconds; total_seconds=$total.Elapsed.TotalSeconds}
    Write-Host ('Publish: {0:N2}s; total: {1:N2}s' -f $build.Elapsed.TotalSeconds, $total.Elapsed.TotalSeconds)
    Get-Item -LiteralPath $application | Select-Object FullName, Length
} catch {
    if ($outputLock) { Write-CandidateJson (Join-Path $OutputDirectory 'publish-timing.json') @{reused=$false; success=$false; total_seconds=$total.Elapsed.TotalSeconds} }
    throw
} finally {
    if ($outputLock) { $outputLock.Dispose() }
    if ($cacheLock) { $cacheLock.Dispose() }
}
