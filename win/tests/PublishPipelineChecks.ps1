param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $root -Force | Out-Null
$scripts = Join-Path $root 'source/win/scripts'
New-Item -ItemType Directory -Path $scripts -Force | Out-Null
$actualScripts = Join-Path $PSScriptRoot '../scripts'
foreach ($name in @('publish.ps1','candidate-common.ps1','deliver-candidate.ps1','measure-release-step.ps1','validate-client-candidate.ps1')) {
    Copy-Item -LiteralPath (Join-Path $actualScripts $name) -Destination $scripts
    $tokens=$null; $errors=$null
    [Management.Automation.Language.Parser]::ParseFile((Join-Path $scripts $name), [ref]$tokens, [ref]$errors) | Out-Null
    if ($errors.Count) { throw ($errors | Out-String) }
}
. (Join-Path $scripts 'candidate-common.ps1')
$source = Join-Path $root 'source/win/src/input.cs'
New-Item -ItemType Directory -Path (Split-Path -Parent $source) -Force | Out-Null
[IO.File]::WriteAllText($source,'original')
$global:pipelineChecks = @{builds=0; sdk='10.0.fixture'; commit='fixture-commit'; fail=$false; mutate=$false; source=$source}
function git {
    $global:LASTEXITCODE=0
    if ($args -contains 'ls-files') { return @('win/src/input.cs','win/scripts/publish.ps1','win/scripts/candidate-common.ps1') }
    $global:LASTEXITCODE=0
    return $global:pipelineChecks.commit
}
function dotnet {
    $global:LASTEXITCODE=0
    if ($args[0] -eq '--version') { return $global:pipelineChecks.sdk }
    $global:pipelineChecks.builds++
    if ($global:pipelineChecks.fail) { $global:LASTEXITCODE=1; return }
    $out = $args[[Array]::IndexOf($args,'-o')+1]
    [IO.File]::WriteAllText((Join-Path $out 'Aurora.exe'), 'fixture-'+$global:pipelineChecks.builds)
    if ($global:pipelineChecks.mutate) { [IO.File]::AppendAllText($global:pipelineChecks.source,'changed during build') }
}
function Assert($Condition,[string]$Message) { if (-not $Condition) { throw $Message }; $script:passed++ }
function Reject([scriptblock]$Operation,[string]$Message) {
    $failed=$false
    try { & $Operation } catch { $failed=$true; Write-Host ('Expected rejection: ' + $_.Exception.Message) }
    Assert $failed $Message
}
$passed=0
$candidate=Join-Path $root 'candidate'
$cache=Join-Path $root 'cache'
$publish=Join-Path $scripts 'publish.ps1'
$deliver=Join-Path $scripts 'deliver-candidate.ps1'
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
Assert ($global:pipelineChecks.builds -eq 1) 'Unchanged candidate rebuilt.'
Assert (Test-Path -LiteralPath $cache) 'Cache was deleted.'
Assert ((Get-Content (Join-Path $candidate 'publish-timing.json') -Raw | ConvertFrom-Json).reused) 'Missing reuse timing.'
Reject { & $deliver -Action Stage -CandidateDirectory $candidate -DestinationDirectory (Join-Path $root 'unapproved') } 'Unapproved delivery accepted.'
$validator=Join-Path $root 'validate.ps1'
[IO.File]::WriteAllText($validator,'param($Executable,$EvidenceDirectory); if (!(Test-Path -LiteralPath $Executable)) { throw "missing" }; Set-Content -LiteralPath (Join-Path $EvidenceDirectory "passed.txt") -Value passed')
& $deliver -Action Validate -CandidateDirectory $candidate -ValidationScript $validator
$destination=Join-Path $root 'delivery'
& $deliver -Action Stage -CandidateDirectory $candidate -DestinationDirectory $destination
Assert ((Get-CandidateFileHash (Join-Path $destination 'Aurora.exe')).Hash -eq (Get-CandidateFileHash (Join-Path $candidate 'Aurora.exe')).Hash) 'Delivery changed candidate.'
Assert ($global:pipelineChecks.builds -eq 1) 'Delivery rebuilt candidate.'
Reject { & $deliver -Action Stage -CandidateDirectory $candidate -DestinationDirectory $destination } 'Existing destination overwritten.'
[IO.File]::AppendAllText((Join-Path $candidate 'Aurora.exe'),'tamper')
Reject { & $deliver -Action Stage -CandidateDirectory $candidate -DestinationDirectory (Join-Path $root 'tampered') } 'Tampered candidate delivered.'
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
Assert ($global:pipelineChecks.builds -eq 2) 'Tampering did not rebuild.'
Assert (!(Test-Path (Join-Path $candidate 'validated.json'))) 'Rebuild retained validation.'
[IO.File]::AppendAllText($source,'changed')
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
Assert ($global:pipelineChecks.builds -eq 3) 'Source change reused candidate.'
$global:pipelineChecks.sdk='different-sdk'
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
Assert ($global:pipelineChecks.builds -eq 4) 'SDK change reused candidate.'
$global:pipelineChecks.commit='another-commit'
& $publish -OutputDirectory $candidate -ArtifactsPath $cache
Assert ($global:pipelineChecks.builds -eq 5) 'Commit change reused candidate.'
& $deliver -Action Validate -CandidateDirectory $candidate -ValidationScript $validator
[IO.File]::WriteAllText($validator,'param($Executable,$EvidenceDirectory); exit 7')
Reject { & $deliver -Action Validate -CandidateDirectory $candidate -ValidationScript $validator } 'Failed validator approved.'
Assert (!(Test-Path (Join-Path $candidate 'validated.json'))) 'Failed validation retained approval.'
$global:pipelineChecks.mutate=$true
[IO.File]::AppendAllText($source,'trigger')
Reject { & $publish -OutputDirectory $candidate -ArtifactsPath $cache } 'Concurrent source change accepted.'
Assert (!(Test-Path (Join-Path $candidate 'candidate.json'))) 'Changed build has successful receipt.'
$global:pipelineChecks.fail=$true
Reject { & $publish -OutputDirectory $candidate -ArtifactsPath $cache } 'Failed build accepted.'
. (Join-Path $scripts 'candidate-common.ps1')
$lock=Open-CandidateLock $cache
try {
    $exclusive=$false
    try { $other=[IO.File]::Open((Join-Path $cache '.candidate.lock'),'OpenOrCreate','ReadWrite','None'); $other.Dispose() } catch [IO.IOException] { $exclusive=$true }
    Assert $exclusive 'Cache lock is not exclusive.'
} finally { $lock.Dispose() }
$measure=Join-Path $scripts 'measure-release-step.ps1'
Reject { & $measure -Stage test-failure -ReceiptDirectory (Join-Path $root 'timings') -Script $validator } 'Timed phase swallowed failure.'
$timing=Get-ChildItem (Join-Path $root 'timings') -Filter '*.json' | Select-Object -First 1
Assert (-not (Get-Content $timing.FullName -Raw | ConvertFrom-Json).success) 'Failure timing missing.'
$originalLocalData=$env:LOCALAPPDATA
try {
    $env:LOCALAPPDATA=Join-Path $root 'local-data'
    $global:pipelineChecks.fail=$false; $global:pipelineChecks.mutate=$false
    & $publish -OutputDirectory (Join-Path $root 'default-candidate')
    $defaultCache=Join-Path $env:LOCALAPPDATA ('AuroraBuildCache/'+(Get-TextDigest $global:pipelineChecks.commit)+'/release-win-x64-single')
    Assert (Test-Path -LiteralPath (Join-Path $defaultCache '.candidate.lock')) 'Default persistent cache missing.'
} finally { $env:LOCALAPPDATA=$originalLocalData }
Write-Host ('Passed {0} pipeline checks.' -f $passed)
