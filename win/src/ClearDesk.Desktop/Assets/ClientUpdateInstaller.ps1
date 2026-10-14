param([Parameter(Mandatory=$true)][string]$Plan)
$ErrorActionPreference='Stop'
function Hash([string]$path){
  $stream=[IO.File]::OpenRead($path);$algorithm=[Security.Cryptography.SHA256]::Create()
  try{return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$algorithm.Dispose()}
}
$stage=[IO.Path]::GetFullPath($PSScriptRoot)
$stageRoot=[IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'AuroraUpdates'))
if([IO.Path]::GetDirectoryName($stage) -ne $stageRoot -or [IO.Path]::GetFileName($stage) -notmatch '^[a-f0-9]{32}$'){throw 'Invalid staging directory.'}
if([IO.Path]::GetFullPath($Plan) -ne (Join-Path $stage 'install.json')){throw 'Invalid plan path.'}
$request=Get-Content -LiteralPath $Plan -Raw -Encoding UTF8 | ConvertFrom-Json
$target=[IO.Path]::GetFullPath($request.target)
$candidate=[IO.Path]::GetFullPath($request.candidate)
if([IO.Path]::GetFileName($target) -ne 'Aurora.exe' -or $candidate -ne (Join-Path $stage 'Aurora.exe') -or $request.sha256 -notmatch '^[A-F0-9]{64}$'){throw 'Invalid update target.'}
$backup=Join-Path ([IO.Path]::GetDirectoryName($target)) ('Aurora.previous-'+[IO.Path]::GetFileName($stage)+'.exe')
$receiptRoot=Join-Path $env:LOCALAPPDATA 'AuroraUpdates'
New-Item -ItemType Directory -Force -Path $receiptRoot | Out-Null
$result=@{status='failed';target=$target;backup=$backup;utc=[DateTimeOffset]::UtcNow.ToString('o')}
$moved=$false;$installed=$false;$oldExited=$false
try {
  if((Hash $candidate) -ne $request.sha256){throw 'Update digest mismatch.'}
  if(-not (Test-Path -LiteralPath $target -PathType Leaf)){throw 'Aurora executable is missing.'}
  [IO.File]::WriteAllText((Join-Path $stage 'ready'),'ready')
  $old=Get-Process -Id ([int]$request.previousId) -ErrorAction SilentlyContinue
  if($old){if(-not $old.WaitForExit(60000)){throw 'Aurora did not close; update was not installed.'}}
  $oldExited=$true
  if((Hash $candidate) -ne $request.sha256){throw 'Update digest mismatch.'}
  if(Test-Path -LiteralPath $backup){throw 'Backup already exists.'}
  Move-Item -LiteralPath $target -Destination $backup;$moved=$true
  # Copy works even when TEMP and the installation are on different volumes.
  $installed=$true;Copy-Item -LiteralPath $candidate -Destination $target
  if((Hash $target) -ne $request.sha256){throw 'Installed digest mismatch.'}
  $fresh=Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -WindowStyle Hidden -PassThru
  if($fresh.WaitForExit(5000)){throw 'Updated Aurora exited during startup.'}
  $result.status='installed'
} catch {
  $result.error=$_.Exception.Message
  if($moved){
    # Never replace an executable that is still running after a startup failure.
    if($fresh -and -not $fresh.HasExited){$result.status='rollback-pending'}
    else {
      if($installed -and (Test-Path -LiteralPath $target)){Remove-Item -LiteralPath $target}
      Move-Item -LiteralPath $backup -Destination $target
      Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -WindowStyle Hidden | Out-Null
      $result.status='rolled-back'
    }
  }elseif($oldExited){
    try {Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) -WindowStyle Hidden | Out-Null;$result.restarted=$true}
    catch {$result.restartError=$_.Exception.Message}
  }
} finally {
  $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $receiptRoot 'last-update.json') -Encoding UTF8
  # Only the checked, task-owned staging directory is recursively removed.
  if($stage -ne $stageRoot -and [IO.Path]::GetDirectoryName($stage) -eq $stageRoot){Remove-Item -LiteralPath $stage -Recurse -Force}
}
