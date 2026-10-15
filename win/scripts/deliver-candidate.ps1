param(
    [Parameter(Mandatory)][ValidateSet('Validate','Stage')][string]$Action,
    [Parameter(Mandatory)][string]$CandidateDirectory,
    [string]$ValidationScript,
    [string]$DestinationDirectory
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
$candidate = [IO.Path]::GetFullPath($CandidateDirectory)
$lock = Open-CandidateLock $candidate
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    $receipt = Read-Candidate $candidate
    if ($Action -eq 'Validate') {
        if (-not $ValidationScript -or -not (Test-Path -LiteralPath $ValidationScript -PathType Leaf)) { throw 'A validation script is required.' }
        $approval = Join-Path $candidate 'validated.json'
        if (Test-Path -LiteralPath $approval) { Remove-Item -LiteralPath $approval }
        $evidence = Join-Path $candidate ('evidence/' + [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $evidence -Force | Out-Null
        # Script contract: accepts these paths, throws on failed checks and checks native exit codes.
        $validationDigest = (Get-CandidateFileHash -LiteralPath $ValidationScript -Algorithm SHA256).Hash
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File ([IO.Path]::GetFullPath($ValidationScript)) -Executable (Join-Path $candidate 'Aurora.exe') -EvidenceDirectory $evidence
        if ($LASTEXITCODE -ne 0) { throw 'Candidate validation failed.' }
        $after = Read-Candidate $candidate
        if ($after.sha256 -ne $receipt.sha256 -or $after.input_sha256 -ne $receipt.input_sha256) { throw 'Candidate changed during validation.' }
        Write-CandidateJson $approval @{sha256=$receipt.sha256; input_sha256=$receipt.input_sha256; validation_script_sha256=$validationDigest; evidence=$evidence; seconds=$watch.Elapsed.TotalSeconds; utc=[DateTimeOffset]::UtcNow.ToString('o')}
    } else {
        $approved = Get-Content -LiteralPath (Join-Path $candidate 'validated.json') -Raw | ConvertFrom-Json
        if ($approved.sha256 -ne $receipt.sha256 -or $approved.input_sha256 -ne $receipt.input_sha256) { throw 'Candidate has not passed validation.' }
        if (-not $DestinationDirectory) { throw 'A fresh delivery destination is required.' }
        $destination = [IO.Path]::GetFullPath($DestinationDirectory)
        if (Test-Path -LiteralPath $destination) { throw 'Delivery destination already exists.' }
        New-Item -ItemType Directory -Path $destination | Out-Null
        Copy-Item -LiteralPath (Join-Path $candidate 'Aurora.exe') -Destination (Join-Path $destination 'Aurora.exe')
        if ((Get-CandidateFileHash -LiteralPath (Join-Path $destination 'Aurora.exe') -Algorithm SHA256).Hash -ne $receipt.sha256) { throw 'Delivery copy digest mismatch.' }
        Copy-Item -LiteralPath (Join-Path $candidate 'candidate.json'), (Join-Path $candidate 'validated.json') -Destination $destination
        Write-CandidateJson (Join-Path $destination 'delivery.json') @{sha256=$receipt.sha256; source_commit=$receipt.source_commit; candidate=$candidate; copy_verify_seconds=$watch.Elapsed.TotalSeconds; utc=[DateTimeOffset]::UtcNow.ToString('o')}
    }
    Write-Host ('{0}: {1:N2}s' -f $Action, $watch.Elapsed.TotalSeconds)
} finally { $lock.Dispose() }
