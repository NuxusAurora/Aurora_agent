param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
$output=[IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $output | Out-Null
$source=Join-Path (Split-Path -Parent $PSScriptRoot) 'src/ClearDesk.Desktop/Assets/ClientUpdateInstaller.ps1'
$checks=[Collections.Generic.List[string]]::new()
function Check([bool]$value,[string]$label){if(-not $value){throw $label};$checks.Add($label)}
function Hash([string]$path){
  $stream=[IO.File]::OpenRead($path);$algorithm=[Security.Cryptography.SHA256]::Create()
  try{return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$algorithm.Dispose()}
}
function Fixture([string]$name,[string]$body){
  $path=Join-Path $output ($name+'.exe')
  Add-Type -TypeDefinition ('public class '+$name+' { public static void Main() { '+$body+' } }') -OutputAssembly $path -OutputType ConsoleApplication
  return $path
}
$old=Fixture 'OldUpdateFixture' 'System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("AURORA_UPDATE_FIXTURE_MARKER"), "old"); System.Threading.Thread.Sleep(8000);'
$good=Fixture 'GoodUpdateFixture' 'System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("AURORA_UPDATE_FIXTURE_MARKER"), "new"); System.Threading.Thread.Sleep(8000);'
$bad=Fixture 'FailedUpdateFixture' 'System.Environment.Exit(1);'
$env:AURORA_UPDATE_FIXTURE_MARKER=Join-Path $output 'marker.txt'
$stages=@();$started=@()
try {
  foreach($case in @('success','startup-failure','bad-digest','locked-target')){
    $caseRoot=Join-Path $output $case;New-Item -ItemType Directory -Force -Path $caseRoot | Out-Null
    $target=Join-Path $caseRoot 'Aurora.exe';Copy-Item -LiteralPath $old -Destination $target
    $data=Join-Path $caseRoot 'user-data.txt';[IO.File]::WriteAllText($data,'preserve user data')
    $stage=Join-Path ([IO.Path]::GetTempPath()) ('AuroraUpdates/'+[Guid]::NewGuid().ToString('N'));$stages+=$stage
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    $candidate=Join-Path $stage 'Aurora.exe';Copy-Item -LiteralPath $(if($case -eq 'startup-failure'){$bad}else{$good}) -Destination $candidate
    $digest=Hash $candidate
    if($case -eq 'bad-digest'){$digest='0'*64}
    $previousId=2147483647
    if($case -eq 'success'){
      $running=[Diagnostics.ProcessStartInfo]::new($target);$running.UseShellExecute=$false;$running.CreateNoWindow=$true
      $previous=[Diagnostics.Process]::Start($running);$started+=$previous;$previousId=$previous.Id
    }
    $plan=Join-Path $stage 'install.json';@{target=$target;candidate=$candidate;sha256=$digest;previousId=$previousId}|ConvertTo-Json|Set-Content -LiteralPath $plan -Encoding UTF8
    $script=Join-Path $stage 'install.ps1';Copy-Item -LiteralPath $source -Destination $script
    $logRoot=Join-Path $caseRoot 'local';$lock=$null
    if($case -eq 'locked-target'){$lock=[IO.File]::Open($target,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)}
    try {
      $info=[Diagnostics.ProcessStartInfo]::new((Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'))
      $info.UseShellExecute=$false;$info.CreateNoWindow=$true
      $info.Arguments='-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$script+'" -Plan "'+$plan+'"'
      $info.EnvironmentVariables['LOCALAPPDATA']=$logRoot
      $worker=[Diagnostics.Process]::Start($info);$started+=$worker
      if($case -eq 'success'){
        $until=[DateTimeOffset]::UtcNow.AddSeconds(6)
        while(-not (Test-Path -LiteralPath (Join-Path $stage 'ready')) -and -not $worker.HasExited -and [DateTimeOffset]::UtcNow -lt $until){Start-Sleep -Milliseconds 50}
        Check ((Test-Path -LiteralPath (Join-Path $stage 'ready')) -and -not $previous.HasExited) 'helper signals readiness before old process closes'
        Check ((Hash $target) -eq (Hash $old)) 'running executable is untouched before normal exit'
      }
      Check ($worker.WaitForExit(30000)) ($case+' installer completes')
    } finally {if($lock){$lock.Dispose()}}
    $receipt=Get-Content -LiteralPath (Join-Path $logRoot 'AuroraUpdates/last-update.json') -Raw -Encoding UTF8|ConvertFrom-Json
    if($case -eq 'success'){
      Check ($receipt.status -eq 'installed') 'success receipt reports installation'
      Check ((Hash $target) -eq (Hash $good)) 'new executable installed'
      Check ((Hash $receipt.backup) -eq (Hash $old)) 'original executable backup retained'
    }else{
      Check ($receipt.status -eq $(if($case -eq 'startup-failure'){'rolled-back'}else{'failed'})) ($case+' accurate outcome')
      Check ((Hash $target) -eq (Hash $old)) ($case+' retains original executable')
    }
    Check ([IO.File]::ReadAllText($data) -eq 'preserve user data') ($case+' leaves user data untouched')
    Check (-not (Test-Path -LiteralPath $stage)) ($case+' cleans owned staging')
    # Fixture processes finish naturally; never terminate a real Aurora instance.
    Start-Sleep -Seconds 4
  }
  $checks | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'checks.json') -Encoding UTF8
}finally{
  Remove-Item Env:AURORA_UPDATE_FIXTURE_MARKER -ErrorAction SilentlyContinue
  foreach($stage in $stages){
    $expected=[IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'AuroraUpdates'))
    $resolved=[IO.Path]::GetFullPath($stage)
    if([IO.Path]::GetDirectoryName($resolved) -ne $expected){throw 'Unexpected cleanup target.'}
    if(Test-Path -LiteralPath $resolved){Remove-Item -LiteralPath $resolved -Recurse -Force}
  }
}
