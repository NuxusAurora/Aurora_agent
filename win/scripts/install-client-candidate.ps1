param([Parameter(Mandatory)][string]$DeliveryDirectory,[Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
. (Join-Path $PSScriptRoot 'backup-snapshot.ps1')
. (Join-Path $PSScriptRoot 'backup-retention.ps1')
$source=Join-Path $DeliveryDirectory 'Aurora.exe'
$install=Join-Path $env:LOCALAPPDATA 'Programs/Aurora'
$target=Join-Path $install 'Aurora.exe'
$data=Join-Path $env:LOCALAPPDATA 'ClearDesk'
$backup=Join-Path $env:LOCALAPPDATA ('AuroraDeploymentBackups/client-install-'+[Guid]::NewGuid().ToString('N'))
$watch=[Diagnostics.Stopwatch]::StartNew()
function Digest([string]$Path) {
    $stream=[IO.File]::OpenRead($Path);$sha=[Security.Cryptography.SHA256]::Create()
    try{return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$sha.Dispose();$stream.Dispose()}
}
function Manifest([string]$Root) {
    return Get-StableBackupManifest -Root $Root
}
$receipt=Get-Content -LiteralPath (Join-Path $DeliveryDirectory 'candidate.json') -Raw|ConvertFrom-Json
$approved=Get-Content -LiteralPath (Join-Path $DeliveryDirectory 'validated.json') -Raw|ConvertFrom-Json
if($receipt.schema -ne 1 -or (Get-Item -LiteralPath $source).Length -ne $receipt.size -or (Digest $source) -ne $receipt.sha256 -or $approved.sha256 -ne $receipt.sha256 -or $approved.input_sha256 -ne $receipt.input_sha256){throw 'Delivery is not the validated candidate.'}
if(-not (Test-Path -LiteralPath $target)){throw 'Official Aurora installation missing.'}
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
Add-Type @'
using System;using System.Runtime.InteropServices;
public static class ProbeInstallWindow {
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
}
'@
$installLock=Open-CandidateLock (Join-Path $env:LOCALAPPDATA 'AuroraDeploymentBackups')
$old=@(Get-Process -Name Aurora -ErrorAction SilentlyContinue|Where-Object {$_.Path -eq $target})
$replaced=$false;$new=$null;$phase='normal-exit';$savedProgram=$null
$dataExisted=Test-Path -LiteralPath $data
try {
    Assert-InstallBackupSpace -ProgramRoot $install -DataRoot $data -BackupRoot (Split-Path -Parent $backup)
    New-Item -ItemType Directory -Path $backup | Out-Null
    & icacls $backup /inheritance:r /grant:r ('*'+$sid+':(OI)(CI)F') '*S-1-5-18:(OI)(CI)F' | Out-Null
    if($LASTEXITCODE){throw 'Backup ACL protection failed.'}
    foreach($process in $old){
        if($process.MainWindowHandle -eq 0 -or -not [ProbeInstallWindow]::PostMessage($process.MainWindowHandle,0x10,[IntPtr]::Zero,[IntPtr]::Zero)){throw 'Could not normally close the identified official Aurora.'}
        if(-not $process.WaitForExit(30000)){throw 'Official Aurora did not exit normally; replacement stopped.'}
    }
    $closedSeconds=$watch.Elapsed.TotalSeconds
    $phase='webview-drain'
    Wait-AuroraWebViewExit -DataRoot $data
    $drainSeconds=$watch.Elapsed.TotalSeconds-$closedSeconds
    $phase='program-backup'
    $programBackup=New-VerifiedDirectoryBackup -SourceRoot $install -BackupParent (Join-Path $backup 'program')
    if(-not $programBackup.Path){throw 'Program installation disappeared before backup.'}
    $savedProgram=Join-Path $programBackup.Path 'Aurora.exe'
    $phase='data-backup'
    $dataBackup=New-VerifiedDirectoryBackup -SourceRoot $data -BackupParent (Join-Path $backup 'data')
    if($dataExisted -and -not $dataBackup.Path){throw 'Data directory disappeared before backup.'}
    $before=$dataBackup.Manifest
    if($before -cne (Manifest $data) -or (Digest $target) -ne (Digest $savedProgram)){throw 'Pre-install source digest mismatch.'}
    $backupSeconds=$watch.Elapsed.TotalSeconds-$closedSeconds
    $phase='replace'
    $replaced=$true
    Copy-Item -LiteralPath $source -Destination $target -Force
    if((Digest $target) -ne $receipt.sha256 -or $before -cne (Manifest $data)){throw 'Installation or data-preservation digest mismatch.'}
    $phase='startup'
    $new=Start-Process -FilePath $target -WorkingDirectory $install -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 8
    $new.Refresh()
    if($new.HasExited -or -not $new.Responding -or $new.MainWindowHandle -eq 0 -or -not [ProbeInstallWindow]::IsWindowVisible($new.MainWindowHandle)){throw 'Official installed Aurora failed process/window verification.'}
    $version=(Get-Item -LiteralPath $target).VersionInfo.ProductVersion
    $result=@{status='installed';source_commit=$receipt.source_commit;sha256=$receipt.sha256;version=$version;target=$target;pid=$new.Id;responding=$true;window_visible=$true;data_unchanged_before_start=$true;backup=$backup;program_backup=$programBackup.Path;data_backup=$dataBackup.Path;data_backup_attempts=$dataBackup.Attempts;normal_exit_seconds=$closedSeconds;webview_drain_seconds=$drainSeconds;backup_verify_seconds=$backupSeconds;total_seconds=$watch.Elapsed.TotalSeconds}
    New-Item -ItemType Directory -Path $EvidenceDirectory -Force|Out-Null
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'local-install.json'),($result|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    # Retention failure must not roll back an already verified, running installation.
    try {
        Complete-InstallBackup -BackupRoot (Split-Path -Parent $backup) -Backup $backup -ProgramPath $programBackup.Path -DataPath $dataBackup.Path
        $retention=Invoke-InstallBackupRetention -BackupRoot (Split-Path -Parent $backup)
        Write-CandidateJson (Join-Path $EvidenceDirectory 'backup-retention.json') $retention
    } catch {
        Write-Warning ('Installation succeeded; backup retention needs attention: '+$_.Exception.Message)
        $retentionError=$_.Exception.Message
        try { Write-CandidateJson (Join-Path $EvidenceDirectory 'backup-retention.json') @{status='needs-attention';message=$retentionError;backup=$backup} }
        catch { Write-Warning ('Could not save retention warning: '+$_.Exception.Message) }
    }
    Write-Output ('Installed '+$version+'; process and visible window verified.')
} catch {
    New-Item -ItemType Directory -Path $EvidenceDirectory -Force|Out-Null
    Write-CandidateJson (Join-Path $EvidenceDirectory ('install-failed-'+[Guid]::NewGuid().ToString('N')+'.json')) @{status='failed';phase=$phase;program_replaced=$replaced;backup=$backup;seconds=$watch.Elapsed.TotalSeconds}
    if($replaced){
        if($new -and -not $new.HasExited){throw 'Startup verification failed with a live process; protected backup retained, no unsafe overwrite attempted.'}
        Copy-Item -LiteralPath $savedProgram -Destination $target -Force
    }
    if(-not @(Get-Process -Name Aurora -ErrorAction SilentlyContinue|Where-Object {$_.Path -eq $target}).Count){Start-Process -FilePath $target -WorkingDirectory $install -WindowStyle Hidden|Out-Null}
    throw
} finally { $installLock.Dispose() }
