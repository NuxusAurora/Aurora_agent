param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../scripts/backup-snapshot.ps1')
$root=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $root){throw 'Use a fresh test directory.'}
$source=Join-Path $root 'source'; New-Item -ItemType Directory -Path (Join-Path $source 'empty') -Force|Out-Null
[IO.File]::WriteAllText((Join-Path $source 'account.json'),'synthetic-account')
[IO.File]::WriteAllText((Join-Path $source 'lockfile'),'transient')
$script:originalRead=${function:Get-BackupFileRecord};$script:readMode='delete-once';$script:readCalls=0;$passed=0
function Assert($Value,[string]$Message){if(-not $Value){throw $Message};$script:passed++}
function Reject([scriptblock]$Operation,[string]$Message){$failed=$false;try{& $Operation}catch{$failed=$true};Assert $failed $Message}
function Get-BackupFileRecord([string]$Path){
    $script:readCalls++
    if($script:readMode -eq 'delete-once' -and [IO.Path]::GetFileName($Path) -eq 'lockfile'){
        $script:readMode='normal';[IO.File]::Delete($Path)
    }
    if($script:readMode -eq 'always-transient'){throw [IO.IOException]::new('synthetic sharing violation',32)}
    if($script:readMode -eq 'denied'){throw [UnauthorizedAccessException]::new('synthetic denied')}
    & $script:originalRead $Path
}
$snapshot=Get-StableBackupManifest -Root $source -TimeoutSeconds 2 -PollMilliseconds 10
Assert ($snapshot -match 'account.json' -and $snapshot -match 'D:empty' -and $snapshot -notmatch 'lockfile') 'Disappearing file prevented a complete stable snapshot.'
Assert (([IO.File]::ReadAllText((Join-Path $source 'account.json'))) -eq 'synthetic-account') 'Snapshot changed user data.'
[IO.File]::WriteAllText((Join-Path $source 'lockfile'),'persistent')
$snapshot=Get-StableBackupManifest -Root $source -TimeoutSeconds 2 -PollMilliseconds 10
Assert ($snapshot -match 'F:lockfile:') 'Persistent lockfile was silently excluded.'
$script:readMode='always-transient'
Reject {Get-StableBackupManifest -Root $source -TimeoutSeconds 0.2 -PollMilliseconds 10} 'Permanent sharing violation accepted as success.'
$script:readMode='denied';$script:readCalls=0
Reject {Get-StableBackupManifest -Root $source -TimeoutSeconds 2 -PollMilliseconds 10} 'Access denial swallowed.'
Assert ($script:readCalls -eq 1) 'Access denial was retried as a transient error.'
$script:readMode='normal';$script:mutateCopy=$true
function Copy-Item {
    param($LiteralPath,$Destination,[switch]$Recurse,[switch]$Force)
    Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
    if($script:mutateCopy){$script:mutateCopy=$false;[IO.File]::AppendAllText((Join-Path $LiteralPath 'account.json'),'settled')}
}
$backup=New-VerifiedDirectoryBackup -SourceRoot $source -BackupParent (Join-Path $root 'backup') -TimeoutSeconds 2
Assert ($backup.Attempts -eq 2) 'Changed source did not require a fresh full backup attempt.'
Assert ($backup.Manifest -ceq (Get-BackupManifest $source) -and $backup.Manifest -ceq (Get-BackupManifest $backup.Path)) 'Backup success was not bound to the complete source digest.'
Assert (Test-Path -LiteralPath (Join-Path $backup.Path 'empty')) 'Backup lost an empty directory.'
Assert (Test-Path -LiteralPath (Join-Path $backup.Path 'lockfile')) 'Backup lost a persistent lockfile.'
Assert (@(Get-ChildItem -LiteralPath (Join-Path $root 'backup') -Directory).Count -eq 2) 'Incomplete backup attempt was overwritten.'
$script:mutateEveryCopy=$true
function Copy-Item {
    param($LiteralPath,$Destination,[switch]$Recurse,[switch]$Force)
    Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
    [IO.File]::AppendAllText((Join-Path $LiteralPath 'account.json'),'changing')
}
Reject {New-VerifiedDirectoryBackup -SourceRoot $source -BackupParent (Join-Path $root 'unstable') -MaximumAttempts 2 -TimeoutSeconds 2} 'Permanently changing data was approved.'
$script:processReads=0;$script:neverExit=$false
function Get-CimInstance {
    param($ClassName,$Filter)
    $script:processReads++
    [pscustomobject]@{CommandLine='msedgewebview2 --user-data-dir=C:\OtherApp\profile'}
    if($script:processReads -eq 1 -or $script:neverExit){[pscustomobject]@{CommandLine=('msedgewebview2 --user-data-dir="'+$source+'\widget-web\fixture"')}}
}
Wait-AuroraWebViewExit -DataRoot $source -TimeoutSeconds 2
Assert ($script:processReads -eq 2) 'WebView wait did not ignore unrelated profiles or wait for the owned profile.'
$script:neverExit=$true
Reject {Wait-AuroraWebViewExit -DataRoot $source -TimeoutSeconds 0.2} 'Live owned WebView accepted as exited.'
Write-Host ('Passed '+$passed+' backup snapshot checks.')
