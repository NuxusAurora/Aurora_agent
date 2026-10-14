param([Parameter(Mandatory=$true)][string]$CandidateDirectory,[Parameter(Mandatory=$true)][string]$ReleaseId)
$ErrorActionPreference='Stop'
if ($ReleaseId -notmatch '^[a-z0-9-]{1,80}$') { throw 'Invalid release ID.' }
$root=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$candidate=[IO.Path]::GetFullPath($CandidateDirectory)
$artifacts=[IO.Path]::GetFullPath((Join-Path $root 'artifacts'))
if (-not $candidate.StartsWith($artifacts+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Candidate must be inside Windows artifacts.' }
foreach($package in @('app','exe')) { if(-not (Test-Path -LiteralPath (Join-Path $candidate ($package+'/Aurora.exe')))) {throw ('Missing '+$package+' package.')} }
$backup=[IO.Path]::GetFullPath((Join-Path $artifacts ('backups/'+$ReleaseId)))
if(Test-Path -LiteralPath $backup) {throw 'Backup already exists; inspect before reuse.'}
New-Item -ItemType Directory -Path $backup | Out-Null
function Hash([string]$path) {
  if(-not [IO.File]::Exists($path)){return $null}
  $stream=[IO.File]::OpenRead($path);$algorithm=[Security.Cryptography.SHA256]::Create()
  try{return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$algorithm.Dispose()}
}
$appPath=Join-Path $artifacts 'app/Aurora.exe';$exePath=Join-Path $artifacts 'exe/Aurora.exe'
$oldProcesses=@(Get-Process -Name Aurora -ErrorAction SilentlyContinue | Where-Object {$_.Path -in @($appPath,$exePath)})
if($oldProcesses.Count -gt 0){
Add-Type @'
using System;using System.Text;using System.Runtime.InteropServices;
public static class AuroraDeploymentClose {
 delegate bool Callback(IntPtr hwnd,IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(Callback cb,IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,Callback cb,IntPtr p);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public static bool Close(uint pid){bool found=false;Callback match=(h,p)=>{uint owner;GetWindowThreadProcessId(h,out owner);var s=new StringBuilder(256);GetWindowText(h,s,s.Capacity);var c=new StringBuilder(256);GetClassName(h,c,c.Capacity);if(owner==pid&&c.ToString().StartsWith("HwndWrapper")&&s.ToString()=="Aurora \u00b7 \u684c\u9762 Agent"){found=PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero)||found;}return true;};EnumWindows((h,p)=>{match(h,p);EnumChildWindows(h,match,p);return true;},IntPtr.Zero);return found;}
}
'@
}
foreach($process in $oldProcesses){
  if(-not $process.CloseMainWindow() -and -not [AuroraDeploymentClose]::Close($process.Id)){throw ('Could not normally close Aurora PID '+$process.Id+'; package was not changed.')}
  if(-not $process.WaitForExit(30000)){throw ('Aurora is still closing PID '+$process.Id+'; package was not changed.')}
}
$data=Join-Path $env:LOCALAPPDATA 'ClearDesk'
$protectedBackup=Join-Path $env:LOCALAPPDATA ('AuroraDeploymentBackups/'+$ReleaseId)
if(Test-Path -LiteralPath $protectedBackup){throw 'Protected data backup already exists.'}
New-Item -ItemType Directory -Path $protectedBackup | Out-Null
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
& icacls $protectedBackup /inheritance:r /grant:r ('*'+$sid+':(OI)(CI)F') '*S-1-5-18:(OI)(CI)F' | Out-Null
if($LASTEXITCODE){throw 'Could not protect data backup ACL.'}
$paths=@('desktop.json','desktop.json.bak','look.json','dock-entries.json','gateway.json','gateway-token.bin','agent-variant.txt','chat-history.json','chat-history.json.bak','planner-context.json','planner-context.json.bak','icon-layout-backup.json','gateway-context/planner-context.json','gateway-context/planner-context.json.bak')
$before=@{}
foreach($relative in $paths){
  $path=Join-Path $data $relative;$before[$relative]=Hash $path
  if([IO.File]::Exists($path)){$target=Join-Path $protectedBackup $relative;New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($target))|Out-Null;Copy-Item -LiteralPath $path -Destination $target}
}
$moved=@();$installed=@()
try{
  foreach($package in @('app','exe')){
    $destination=[IO.Path]::GetFullPath((Join-Path $artifacts $package));$old=[IO.Path]::GetFullPath((Join-Path $backup $package))
    if($destination -ne (Join-Path $artifacts $package) -or -not $old.StartsWith($backup+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Unexpected move destination.'}
    if(Test-Path -LiteralPath $destination){Move-Item -LiteralPath $destination -Destination $old;$moved+=$package}
    $installed+=$package;Copy-Item -LiteralPath (Join-Path $candidate $package) -Destination $destination -Recurse
    foreach($file in Get-ChildItem -LiteralPath (Join-Path $candidate $package) -Recurse -File){
      $relative=$file.FullName.Substring((Join-Path $candidate $package).Length+1)
      if((Hash $file.FullName) -ne (Hash (Join-Path $destination $relative))){throw ('Package digest mismatch: '+$relative)}
    }
  }
  foreach($relative in $paths){if($before[$relative] -ne (Hash (Join-Path $data $relative))){throw ('Persistent file changed during deployment: '+$relative)}}
}catch{
  foreach($package in $installed){$failed=Join-Path $backup ($package+'-failed');$partial=Join-Path $artifacts $package;if(Test-Path -LiteralPath $partial){Move-Item -LiteralPath $partial -Destination $failed}}
  foreach($package in $moved){Move-Item -LiteralPath (Join-Path $backup $package) -Destination (Join-Path $artifacts $package)}
  throw
}
$receipt=@{release=$ReleaseId;candidate=$candidate;package_backup=$backup;protected_data_backup=$protectedBackup;previous_pids=@($oldProcesses|ForEach-Object{$_.Id});existing_data_preserved=$true;before=$before;utc=[DateTimeOffset]::UtcNow.ToString('o')}
[IO.File]::WriteAllText((Join-Path $candidate 'evidence/client-deployment.json'),($receipt|ConvertTo-Json -Depth 5),(New-Object Text.UTF8Encoding($false)))
Write-Output 'Full app and single-file packages installed; existing data preserved.'
Write-Output ('package_backup='+$backup)
Write-Output ('protected_data_backup='+$protectedBackup)
