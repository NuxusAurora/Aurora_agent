param([string]$InputDirectory='C:\InstallerInput', [string]$EvidenceDirectory='C:\Evidence')
$ErrorActionPreference='Stop'
# This script may install dependencies only in the disposable Sandbox guest.
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or $InputDirectory -ne 'C:\InstallerInput' -or $EvidenceDirectory -ne 'C:\Evidence') { throw 'Windows Sandbox guest required.' }
$runtimeKey='SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
function RuntimeState {
    $versions=@()
    foreach($hive in @([Microsoft.Win32.RegistryHive]::LocalMachine,[Microsoft.Win32.RegistryHive]::CurrentUser)) {
        $base=[Microsoft.Win32.RegistryKey]::OpenBaseKey($hive,[Microsoft.Win32.RegistryView]::Registry32)
        try { $key=$base.OpenSubKey($runtimeKey); if($key){try{$versions+=@{hive=$hive.ToString();version=$key.GetValue('pv')}}finally{$key.Dispose()}} } finally{$base.Dispose()}
    }
    return @($versions)
}
function Save($name,$value) { $value | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$EvidenceDirectory\$name.json" -Encoding UTF8 }
$checks=New-Object 'Collections.Generic.List[string]'
function Check($condition,$name){if(!$condition){throw $name};$checks.Add($name)}
function Run($exe,$arguments){$p=Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -WindowStyle Hidden;if(!$p.WaitForExit(240000)){throw 'Process timeout'};Check ($p.ExitCode -eq 0) "Process succeeded: $exe"}
try {
    $before=RuntimeState
    Save 'initial-system' @{user=$env:USERNAME;computer=$env:COMPUTERNAME;os=[Environment]::OSVersion.VersionString;runtime=$before;network=@(Get-NetAdapter | Select-Object Name,Status)}
    Check (@($before | Where-Object {$_.version -and $_.version -ne '0.0.0.0'}).Count -eq 0) 'Fresh Sandbox has no registered WebView2 Runtime'
    $setup=Join-Path $InputDirectory 'Aurora-Setup-1.0.5-win-x64.exe'
    $install='C:\AuroraCandidate'
    $data=Join-Path $env:LOCALAPPDATA 'ClearDesk'
    New-Item -ItemType Directory -Force -Path $data | Out-Null
    foreach($file in @('account.dat','preferences.json','memory.md','soul.md','conversation.json','recovery.dat')) { Set-Content "$data\$file" "isolated-test-$file" }
    $hashes=Get-ChildItem $data | Get-FileHash
    Save 'wizard-ready' @{installer=$setup;sha256=(Get-FileHash $setup).Hash;install=$install;runtimeAbsent=$true}
    # The actual interactive wizard is inspected through the host Sandbox window.
    $wizard=Start-Process $setup -ArgumentList "/DIR=$install /LOG=$EvidenceDirectory\wizard-install.log" -PassThru
    $wizard.WaitForExit()
    Check ($wizard.ExitCode -eq 0) 'Interactive installer completed successfully'
    Check (Test-Path "$install\Aurora.exe") 'Interactive installation produced Aurora.exe'
    $after=RuntimeState
    Check (@($after | Where-Object {$_.version -and $_.version -ne '0.0.0.0'}).Count -gt 0) 'Bundled offline installer provisioned WebView2 Runtime'
    Save 'runtime-after-install' $after
    Check (!(Get-Process Aurora -ErrorAction SilentlyContinue)) 'Unchecked launch option did not start Aurora'
    foreach($item in $hashes){Check ((Get-FileHash $item.Path).Hash -eq $item.Hash) "Install preserved $([IO.Path]::GetFileName($item.Path))"}
    $probe=Join-Path $EvidenceDirectory 'client-smoke'
    New-Item -ItemType Directory -Force $probe | Out-Null
    Copy-Item "$install\Aurora.exe" "$probe\download-fixture.exe"
    Run "$install\Aurora.exe" "--more-functions-smoke $probe"
    Check (Test-Path "$probe\checks.json") 'Installed self-contained client passed smoke on fresh Windows'
    # Re-run with the dependency now present, then uninstall only the guest app.
    Run $setup "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=$EvidenceDirectory\runtime-present-reinstall.log"
    Run "$install\unins000.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=$EvidenceDirectory\uninstall.log"
    Check (!(Test-Path "$install\Aurora.exe")) 'Guest uninstall removed app'
    foreach($item in $hashes){Check ((Get-FileHash $item.Path).Hash -eq $item.Hash) "Uninstall preserved $([IO.Path]::GetFileName($item.Path))"}
    Check (@(RuntimeState).Count -gt 0) 'Uninstall retained shared WebView2 Runtime'
    Save 'checks' $checks
    Save 'result' @{status='passed';checks=$checks.Count;installerSha256=(Get-FileHash $setup).Hash}
} catch { Save 'result' @{status='failed';error=$_.Exception.ToString();completedChecks=@($checks)} }
