# Full directory snapshots. No cache/lockfile names are excluded.
function Get-BackupFileRecord([string]$Path) {
    $stream=[IO.File]::OpenRead($Path); $sha=[Security.Cryptography.SHA256]::Create()
    try { return $stream.Length.ToString()+':'+[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
    finally { $sha.Dispose(); $stream.Dispose() }
}
function Test-BackupTransient($Failure) {
    $errorObject=$Failure.Exception.GetBaseException()
    return $errorObject -is [IO.IOException] -and (($errorObject.HResult -band 65535) -in @(2,3,32,33))
}
function Get-BackupManifest([string]$Root) {
    $Root=[IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar)
    try { $attributes=[IO.File]::GetAttributes($Root) }
    catch { if(Test-BackupTransient $_){
        $code=$_.Exception.GetBaseException().HResult -band 65535
        if($code -in @(2,3)){return 'root:absent'}
    }; throw }
    if(-not ($attributes -band [IO.FileAttributes]::Directory) -or ($attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Backup root must be a real directory.'}
    $records=[Collections.Generic.List[string]]::new(); $records.Add('root:present')
    $folders=[Collections.Generic.Stack[IO.DirectoryInfo]]::new(); $folders.Push([IO.DirectoryInfo]::new($Root))
    while($folders.Count){
        foreach($entry in $folders.Pop().GetFileSystemInfos()){
            if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Backup source contains a reparse point.'}
            $relative=$entry.FullName.Substring($Root.Length+1)
            if($entry -is [IO.DirectoryInfo]){$records.Add('D:'+ $relative); $folders.Push($entry)}
            else {$records.Add('F:'+ $relative+':'+(Get-BackupFileRecord $entry.FullName))}
        }
    }
    return ($records | Sort-Object -CaseSensitive) -join "`n"
}
function Get-StableBackupManifest {
    param([string]$Root,[double]$TimeoutSeconds=60,[int]$PollMilliseconds=300)
    $watch=[Diagnostics.Stopwatch]::StartNew(); $previous=$null
    while($true){
        try {
            $current=Get-BackupManifest $Root
            if($null -ne $previous -and $current -ceq $previous){return $current}
            $previous=$current
        } catch { if(-not (Test-BackupTransient $_)){throw}; $previous=$null }
        if($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds){throw 'Backup directory did not stabilize; no replacement is allowed.'}
        Start-Sleep -Milliseconds $PollMilliseconds
    }
}
function New-VerifiedDirectoryBackup {
    param([string]$SourceRoot,[string]$BackupParent,[int]$MaximumAttempts=3,[double]$TimeoutSeconds=60)
    New-Item -ItemType Directory -Path $BackupParent -Force | Out-Null
    for($attempt=1;$attempt -le $MaximumAttempts;$attempt++){
        $changed=$false
        try {
            $before=Get-StableBackupManifest -Root $SourceRoot -TimeoutSeconds $TimeoutSeconds
            if($before -ceq 'root:absent'){return [pscustomobject]@{Path=$null;Manifest=$before;Attempts=$attempt}}
            $destination=Join-Path $BackupParent ('snapshot-'+[Guid]::NewGuid().ToString('N'))
            Copy-Item -LiteralPath $SourceRoot -Destination $destination -Recurse -Force
            $after=Get-StableBackupManifest -Root $SourceRoot -TimeoutSeconds $TimeoutSeconds
            $copied=Get-StableBackupManifest -Root $destination -TimeoutSeconds $TimeoutSeconds
            if($before -cne $after -or $after -cne $copied){$changed=$true; throw 'Full backup digest mismatch.'}
            return [pscustomobject]@{Path=$destination;Manifest=$after;Attempts=$attempt}
        } catch {
            if($attempt -eq $MaximumAttempts -or (-not $changed -and -not (Test-BackupTransient $_))){throw}
            # Preserve incomplete attempts inside the protected backup directory.
        }
    }
}
function Wait-AuroraWebViewExit {
    param([string]$DataRoot,[double]$TimeoutSeconds=30)
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do {
        $owned=@(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" | Where-Object {
            $_.CommandLine -and $_.CommandLine.IndexOf($DataRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if(-not $owned.Count){return}
        if($watch.Elapsed.TotalSeconds -ge $TimeoutSeconds){throw 'Aurora WebView processes have not exited; replacement stopped.'}
        Start-Sleep -Milliseconds 300
    } while($true)
}
