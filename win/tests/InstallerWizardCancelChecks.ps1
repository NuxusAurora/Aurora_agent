$ErrorActionPreference='Stop'
if($env:USERNAME -ne 'WDAGUtilityAccount' -or !(Test-Path C:\InstallerInput\Aurora-Setup-1.0.5-win-x64.exe) -or !(Test-Path C:\Evidence)){throw 'Disposable Sandbox guest required.'}
$app='C:\AuroraCancelled'
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Aurora.Desktop.Windows_is1'
if((Test-Path $app) -or (Test-Path $key)){throw 'Cancellation test requires no prior Aurora installation.'}
$hashes=Get-ChildItem "$env:LOCALAPPDATA\ClearDesk" -File | Get-FileHash
$wizard=Start-Process C:\InstallerInput\Aurora-Setup-1.0.5-win-x64.exe -ArgumentList '/DIR=C:\AuroraCancelled /LOG=C:\Evidence\wizard-cancel.log' -PassThru
$wizard.WaitForExit()
$result=@{exitCode=$wizard.ExitCode;noApplication=!(Test-Path "$app\Aurora.exe");noRegistration=!(Test-Path $key);dataPreserved=$true}
foreach($file in $hashes){if((Get-FileHash $file.Path).Hash -ne $file.Hash){$result.dataPreserved=$false}}
$result.status=if($result.exitCode -eq 2 -and $result.noApplication -and $result.noRegistration -and $result.dataPreserved){'passed'}else{'failed'}
$result | ConvertTo-Json | Set-Content C:\Evidence\cancel-result.json -Encoding UTF8
if($result.status -ne 'passed'){exit 1}
