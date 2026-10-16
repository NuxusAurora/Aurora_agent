param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/candidate-common.ps1"
. "$PSScriptRoot/backup-snapshot.ps1"
. "$PSScriptRoot/backup-retention.ps1"
$root=Join-Path (Join-Path $TestDirectory ([Guid]::NewGuid().ToString('N'))) 'AuroraDeploymentBackups'
New-Item -ItemType Directory -Path $root -Force|Out-Null
function Assert($Condition,[string]$Message){if(-not $Condition){throw $Message}}
function Fixture([int]$Index){
    $path=Join-Path $root ('client-install-'+$Index.ToString('x32'))
    $program=Join-Path $path 'program/snapshot-test';$data=Join-Path $path 'data/snapshot-test'
    New-Item -ItemType Directory -Path $program,$data -Force|Out-Null
    [IO.File]::WriteAllText((Join-Path $program 'Aurora.exe'),'fixture executable')
    [IO.File]::WriteAllText((Join-Path $data 'chat-history.json'),'preserved fixture')
    Complete-InstallBackup -BackupRoot $root -Backup $path -ProgramPath $program -DataPath $data -CompletedUtc ([DateTimeOffset]::UtcNow.AddMinutes($Index))
    return $path
}
$one=Fixture 1;$two=Fixture 2;$three=Fixture 3
$unknown=Join-Path $root 'client-install-00000000000000000000000000000004'
New-Item -ItemType Directory -Path $unknown|Out-Null
$unrelated=Join-Path $root 'formal-do-not-delete';New-Item -ItemType Directory -Path $unrelated|Out-Null
$dry=Invoke-InstallBackupRetention -BackupRoot $root -WhatIf
Assert (Test-Path -LiteralPath $one) 'WhatIf deleted a backup'
$result=Invoke-InstallBackupRetention -BackupRoot $root
Assert (-not (Test-Path -LiteralPath $one)) 'Old backup retained'
Assert ((Test-Path -LiteralPath $two) -and (Test-Path -LiteralPath $three)) 'Newest two missing'
Assert ((Test-Path -LiteralPath $unknown) -and (Test-Path -LiteralPath $unrelated)) 'Unmanaged directory deleted'
$four=Fixture 5
[IO.File]::AppendAllText((Join-Path $four 'program/snapshot-test/Aurora.exe'),'corruption')
$failed=$false;try{Invoke-InstallBackupRetention -BackupRoot $root|Out-Null}catch{$failed=$true}
Assert $failed 'Corruption was accepted'
Assert (Test-Path -LiteralPath $two) 'Deleted before validating retained backups'
$failed=$false;try{Get-InstallBackupPath -BackupRoot $root -Backup (Join-Path $TestDirectory 'outside')|Out-Null}catch{$failed=$true}
Assert $failed 'Outside path accepted'
$link=Join-Path $root 'client-install-00000000000000000000000000000006'
New-Item -ItemType Junction -Path $link -Target $unrelated|Out-Null
$failed=$false;try{Get-InstallBackupPath -BackupRoot $root -Backup $link|Out-Null}catch{$failed=$true}
Assert $failed 'Junction accepted'
Remove-Item -LiteralPath $link -Force
$failed=$false;try{Assert-InstallBackupSpace -ProgramRoot (Join-Path $three 'program') -DataRoot (Join-Path $three 'data') -BackupRoot $root -AvailableBytes 1}catch{$failed=$true}
Assert $failed 'Low space accepted'
Assert-InstallBackupSpace -ProgramRoot (Join-Path $three 'program') -DataRoot (Join-Path $three 'data') -BackupRoot $root -AvailableBytes 10GB
Write-Output 'PASS: retention, WhatIf, corruption, unmanaged/incomplete preservation, containment, junction and disk-space guards.'
