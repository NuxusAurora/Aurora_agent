function Get-CandidateFileHash {
    param([Alias('LiteralPath')][string]$Path, [string]$Algorithm = 'SHA256')
    $stream = [IO.File]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [pscustomobject]@{Hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')} }
    finally { $sha.Dispose(); $stream.Dispose() }
}
function Get-TextDigest([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Write-CandidateJson([string]$Path, $Value) {
    $temporary = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    try {
        [IO.File]::WriteAllText($temporary, ($Value | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
        Move-Item -LiteralPath $temporary -Destination $Path -Force
    } finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
}
function Open-CandidateLock([string]$Directory) {
    New-Item -ItemType Directory -Path $Directory -Force | Out-Null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try { return [IO.File]::Open((Join-Path $Directory '.candidate.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] {
            if ($watch.Elapsed.TotalMinutes -ge 10) { throw 'Timed out waiting for candidate/cache lock.' }
            Start-Sleep -Milliseconds 250
        }
    }
}
function Get-PublishInputDigest([string]$Root) {
    $files = @(& git -C $Root -c core.quotepath=false ls-files -co --exclude-standard)
    if ($LASTEXITCODE) { throw 'Cannot enumerate source inputs.' }
    $lines = foreach ($relative in ($files | Sort-Object -Unique)) {
        if ($relative -match '^win/src/' -or $relative -match '(^|/)(Directory\.(Build|Packages)\.(props|targets)|global\.json|[Nn]u[Gg]et\.[Cc]onfig)$' -or $relative -match '^win/scripts/(publish|candidate-common)\.ps1$') {
            $path = Join-Path $Root $relative
            if (Test-Path -LiteralPath $path -PathType Leaf) { $relative + ':' + (Get-CandidateFileHash -LiteralPath $path -Algorithm SHA256).Hash }
        }
    }
    $sdk = & dotnet --version
    if ($LASTEXITCODE) { throw 'Cannot determine SDK version.' }
    $commit = & git -C $Root rev-parse HEAD
    if ($LASTEXITCODE) { throw 'Cannot determine source commit.' }
    return Get-TextDigest (($lines -join "`n") + "`ncommit=$commit;sdk=$sdk;Release;win-x64;self-contained;single-file;untrimmed;no-symbols")
}
function Read-Candidate([string]$Directory) {
    $receipt = Get-Content -LiteralPath (Join-Path $Directory 'candidate.json') -Raw | ConvertFrom-Json
    if ($receipt.schema -ne 1 -or (Get-Item -LiteralPath (Join-Path $Directory 'Aurora.exe')).Length -ne $receipt.size -or (Get-CandidateFileHash -LiteralPath (Join-Path $Directory 'Aurora.exe') -Algorithm SHA256).Hash -ne $receipt.sha256) { throw 'Candidate digest/size mismatch.' }
    return $receipt
}
