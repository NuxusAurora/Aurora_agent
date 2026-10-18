# Caller must hold the AuroraDeploymentBackups .candidate.lock throughout.
function Assert-BackupTree([string]$Path) {
    $entry=Get-Item -LiteralPath $Path -Force
    if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Backup tree contains a reparse point.'}
    if($entry.PSIsContainer){foreach($child in Get-ChildItem -LiteralPath $Path -Force){Assert-BackupTree $child.FullName}}
}
function Get-InstallBackupPath([string]$BackupRoot,[string]$Backup) {
    $root=[IO.Path]::GetFullPath($BackupRoot).TrimEnd('\')
    $path=[IO.Path]::GetFullPath($Backup).TrimEnd('\')
    if([IO.Path]::GetFileName($root) -ne 'AuroraDeploymentBackups' -or
       [IO.Path]::GetDirectoryName($path) -ne $root -or
       [IO.Path]::GetFileName($path) -notmatch '^client-install-[a-f0-9]{32}$'){throw 'Backup path is outside the managed installation backup scope.'}
    # Check every ancestor, not only the leaf, before reading or deleting.
    $ancestor=$path
    while($ancestor){
        if((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Backup path contains a reparse point.'}
        $ancestor=[IO.Path]::GetDirectoryName($ancestor)
    }
    Assert-BackupTree $path
    return $path
}
function Get-InstallSnapshotPath([string]$Backup,[string]$Relative,[string]$Kind) {
    if($Relative -notmatch ('^'+$Kind+'[\\/]snapshot-[a-zA-Z0-9-]+$')){throw 'Invalid snapshot path.'}
    $path=[IO.Path]::GetFullPath((Join-Path $Backup $Relative))
    if(-not (Test-Path -LiteralPath $path -PathType Container)){throw 'Snapshot missing.'}
    return $path
}
function Get-InstallManifestDigest([string]$Manifest) {
    # Ordinal ordering is identical on .NET Framework/NLS and .NET/ICU.
    $records=$Manifest.Split([char]10)
    [Array]::Sort($records,[StringComparer]::Ordinal)
    return Get-TextDigest ($records -join "`n")
}
function Test-LegacyInstallManifest([string]$Manifest,[string]$Expected) {
    if((Get-TextDigest $Manifest) -ceq $Expected){return $true}
    # Schema 1 used Sort-Object's runtime-dependent collation. Reproduce the
    # other original runtime's ordering without rewriting or trusting new hashes.
    $peer=if($PSVersionTable.PSVersion.Major -ge 6){
        Join-Path $env:WINDIR 'System32/WindowsPowerShell/v1.0/powershell.exe'
    }else{(Get-Command pwsh.exe -CommandType Application -ErrorAction SilentlyContinue|Select-Object -First 1).Source}
    if(-not $peer -or -not (Test-Path -LiteralPath $peer -PathType Leaf)){throw 'Original legacy backup ordering runtime is unavailable.'}
    $script=@'
$ErrorActionPreference='Stop'
$payload=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::In.ReadToEnd()))|ConvertFrom-Json
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::GetCultureInfo($payload.culture)
$manifest=($payload.manifest.Split([char]10)|Sort-Object -CaseSensitive) -join "`n"
$sha=[Security.Cryptography.SHA256]::Create()
try{[Console]::Write([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($manifest))).Replace('-','').ToLowerInvariant())}finally{$sha.Dispose()}
'@
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=$peer;$start.Arguments='-NoLogo -NoProfile -NonInteractive -EncodedCommand '+[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start;$started=$false
    $payload=@{manifest=$Manifest;culture=[Globalization.CultureInfo]::CurrentCulture.Name}|ConvertTo-Json -Compress
    $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($payload))
    $watch=[Diagnostics.Stopwatch]::StartNew()
    try{
        if(-not $process.Start()){throw 'Legacy backup ordering helper could not start.'}
        $started=$true
        $output=$process.StandardOutput.ReadToEndAsync();$errors=$process.StandardError.ReadToEndAsync()
        $writing=$process.StandardInput.WriteAsync($encoded)
        if(-not $writing.Wait(20000)){throw 'Legacy backup ordering input timed out.'}
        $null=$writing.GetAwaiter().GetResult();$process.StandardInput.Close()
        $remaining=[Math]::Max(1,20000-[int]$watch.ElapsedMilliseconds)
        if(-not $process.WaitForExit($remaining)){throw 'Legacy backup ordering verification timed out.'}
        $digest=$output.GetAwaiter().GetResult();$null=$errors.GetAwaiter().GetResult()
        if($process.ExitCode -ne 0 -or $digest -cnotmatch '^[a-f0-9]{64}$'){throw 'Legacy backup ordering verification failed.'}
        return $digest -ceq $Expected
    }finally{if($started -and -not $process.HasExited){$process.Kill();$process.WaitForExit()};$process.Dispose()}
}
function Assert-InstallBackupMarker($Marker) {
    if($Marker.schema -notin @(1,2)){throw 'Unsupported backup marker.'}
    if($Marker.schema -eq 2 -and $Marker.manifest_format -cne 'ordinal-v1'){throw 'Unsupported backup manifest format.'}
}
function Test-InstallManifest([string]$Manifest,[string]$Expected,$Marker) {
    if($Marker.schema -eq 1){return Test-LegacyInstallManifest $Manifest $Expected}
    return (Get-InstallManifestDigest $Manifest) -ceq $Expected
}
function Complete-InstallBackup {
    param([string]$BackupRoot,[string]$Backup,[string]$ProgramPath,[AllowNull()][string]$DataPath,
          [DateTimeOffset]$CompletedUtc=[DateTimeOffset]::UtcNow)
    $path=Get-InstallBackupPath $BackupRoot $Backup
    $programRelative=$ProgramPath.Substring($path.Length+1)
    $program=Get-InstallSnapshotPath $path $programRelative 'program'
    if(-not (Test-Path -LiteralPath (Join-Path $program 'Aurora.exe') -PathType Leaf)){throw 'Recoverable program executable missing.'}
    $programManifest=Get-StableBackupManifest $program
    $dataRelative=$null;$dataDigest=$null
    if($DataPath){
        $dataRelative=$DataPath.Substring($path.Length+1)
        $dataSnapshot=Get-InstallSnapshotPath $path $dataRelative 'data'
        $dataDigest=Get-InstallManifestDigest (Get-StableBackupManifest $dataSnapshot)
    }
    Write-CandidateJson (Join-Path $path 'complete.json') @{
        schema=2;manifest_format='ordinal-v1';completed_utc=$CompletedUtc.ToString('o');program=$programRelative;data=$dataRelative
        program_manifest_sha256=(Get-InstallManifestDigest $programManifest);data_manifest_sha256=$dataDigest
    }
}
function Test-CompleteInstallBackup([string]$Path,$Marker) {
    Assert-InstallBackupMarker $Marker
    $program=Get-InstallSnapshotPath $Path $Marker.program 'program'
    if(-not (Test-Path -LiteralPath (Join-Path $program 'Aurora.exe') -PathType Leaf) -or
       -not (Test-InstallManifest (Get-BackupManifest $program) $Marker.program_manifest_sha256 $Marker)){throw 'Retained program backup digest mismatch.'}
    if($Marker.data){
        $dataSnapshot=Get-InstallSnapshotPath $Path $Marker.data 'data'
        if(-not (Test-InstallManifest (Get-BackupManifest $dataSnapshot) $Marker.data_manifest_sha256 $Marker)){throw 'Retained data backup digest mismatch.'}
    }elseif($Marker.data_manifest_sha256){throw 'Invalid absent-data marker.'}
}
function Invoke-InstallBackupRetention {
    [CmdletBinding(SupportsShouldProcess)]param([string]$BackupRoot)
    $complete=@(foreach($entry in Get-ChildItem -LiteralPath $BackupRoot -Directory -Force){
        if($entry.Name -notmatch '^client-install-[a-f0-9]{32}$'){continue}
        $path=Get-InstallBackupPath $BackupRoot $entry.FullName
        $markerPath=Join-Path $path 'complete.json'
        if(-not (Test-Path -LiteralPath $markerPath -PathType Leaf)){continue}
        $marker=Get-Content -LiteralPath $markerPath -Raw|ConvertFrom-Json
        Assert-InstallBackupMarker $marker
        [pscustomobject]@{Path=$path;Marker=$marker;Time=[DateTimeOffset]::Parse($marker.completed_utc)}
    })
    $ordered=@($complete|Sort-Object @{Expression='Time';Descending=$true},Path)
    $kept=@($ordered|Select-Object -First 2)
    # Validate BOTH survivors before deleting anything. Corruption fails closed.
    foreach($item in $kept){Test-CompleteInstallBackup $item.Path $item.Marker}
    $removed=@()
    if($kept.Count -eq 2){foreach($item in @($ordered|Select-Object -Skip 2)){
        $path=Get-InstallBackupPath $BackupRoot $item.Path
        if($PSCmdlet.ShouldProcess($path,'Delete obsolete complete installation backup')){
            Remove-Item -LiteralPath $path -Recurse -Force
            $removed+=$path
        }
    }}
    return [pscustomobject]@{kept=@($kept|ForEach-Object{$_.Path});removed=$removed}
}
function Assert-InstallBackupSpace {
    param([string]$ProgramRoot,[string]$DataRoot,[string]$BackupRoot,[long]$AvailableBytes=-1)
    [long]$bytes=0
    foreach($path in @($ProgramRoot,$DataRoot)){
        if(Test-Path -LiteralPath $path){
            Assert-BackupTree $path
            foreach($file in Get-ChildItem -LiteralPath $path -File -Recurse -Force){$bytes+=$file.Length}
        }
    }
    if($AvailableBytes -lt 0){$AvailableBytes=([IO.DriveInfo]::new([IO.Path]::GetPathRoot([IO.Path]::GetFullPath($BackupRoot)))).AvailableFreeSpace}
    # Three snapshot attempts are possible; reserve space for all, plus 1 GiB.
    $required=3*$bytes+1GB
    if($AvailableBytes -lt $required){throw ('Insufficient disk space for verified backups: need '+$required+' bytes, available '+$AvailableBytes+'. Installation stopped.')}
}
