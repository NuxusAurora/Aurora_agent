param(
    [Parameter(Mandatory)][string]$Stage,
    [Parameter(Mandatory)][string]$ReceiptDirectory,
    [Parameter(Mandatory)][string]$Script,
    [string[]]$ScriptArguments = @()
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
if ($Stage -notmatch '^[a-z0-9-]{1,60}$') { throw 'Invalid stage name.' }
New-Item -ItemType Directory -Path $ReceiptDirectory -Force | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$success = $false
try {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File ([IO.Path]::GetFullPath($Script)) @ScriptArguments
    if ($LASTEXITCODE -ne 0) { throw ('Release stage failed: ' + $Stage) }
    $success = $true
} finally {
    $watch.Stop()
    # Arguments, command text and output can contain credentials; never persist them here.
    Write-CandidateJson (Join-Path $ReceiptDirectory ($Stage + '-' + [Guid]::NewGuid().ToString('N') + '.json')) @{stage=$Stage; success=$success; seconds=$watch.Elapsed.TotalSeconds; utc=[DateTimeOffset]::UtcNow.ToString('o')}
    Write-Host ('{0}: {1:N2}s; success={2}' -f $Stage, $watch.Elapsed.TotalSeconds, $success)
}
