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
        $dataDigest=Get-TextDigest (Get-StableBackupManifest $dataSnapshot)
    }
    Write-CandidateJson (Join-Path $path 'complete.json') @{
        schema=1;completed_utc=$CompletedUtc.ToString('o');program=$programRelative;data=$dataRelative
        program_manifest_sha256=(Get-TextDigest $programManifest);data_manifest_sha256=$dataDigest
    }
}
function Test-CompleteInstallBackup([string]$Path,$Marker) {
    if($Marker.schema -ne 1){throw 'Unsupported backup marker.'}
    $program=Get-InstallSnapshotPath $Path $Marker.program 'program'
    if(-not (Test-Path -LiteralPath (Join-Path $program 'Aurora.exe') -PathType Leaf) -or
       (Get-TextDigest (Get-BackupManifest $program)) -cne $Marker.program_manifest_sha256){throw 'Retained program backup digest mismatch.'}
    if($Marker.data){
        $dataSnapshot=Get-InstallSnapshotPath $Path $Marker.data 'data'
        if((Get-TextDigest (Get-BackupManifest $dataSnapshot)) -cne $Marker.data_manifest_sha256){throw 'Retained data backup digest mismatch.'}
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
        if($marker.schema -ne 1){throw 'Unsupported backup marker.'}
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
