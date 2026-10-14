param(
    [Parameter(Mandatory)][string]$OldInstaller,
    [Parameter(Mandatory)][string]$NewInstaller,
    [Parameter(Mandatory)][string]$OldPayload,
    [Parameter(Mandatory)][string]$NewPayload,
    [Parameter(Mandatory)][string]$TestRoot,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [Parameter(Mandatory)][string]$Baseline
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($TestRoot)
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
if ($root -notlike '*\codex-work\aurora-installer-20261014\*') { throw 'Test directory must be task-owned.' }
$install = Join-Path $root 'application'
$data = Join-Path $root 'user-data/ClearDesk'
$key = 'HKCU:/Software/Microsoft/Windows/CurrentVersion/Uninstall/Aurora.Installer.Validation_is1'
if (Test-Path $key) { throw 'Existing validation installation; refuse to overwrite.' }
$name = 'Aurora Installer Validation'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$name/$name.lnk"
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) "$name.lnk"
if ((Test-Path $shortcut) -or (Test-Path $desktop)) { throw 'Existing validation shortcuts.' }
New-Item -ItemType Directory -Force $data,$EvidenceDirectory | Out-Null
$checks = [Collections.Generic.List[string]]::new()
$existingProcesses = @(Get-Process Aurora -ErrorAction SilentlyContinue | Select-Object Id,Path)
function Check($condition, $label) { if (!$condition) { throw $label }; $checks.Add($label) }
function Run($file, $arguments) {
    $p = Start-Process -FilePath ([IO.Path]::GetFullPath($file)) -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(180000)) { throw 'Installer timeout; preserve test environment.' }
    Check ($p.ExitCode -eq 0) "Installer exit code $($p.ExitCode): $([IO.Path]::GetFileName($file))"
}
# Fixture files model the existing external data contract; never copy credentials.
foreach ($file in @('account.dat','preferences.json','memory.md','soul.md','conversation.json','recovery.dat')) {
    Set-Content -LiteralPath (Join-Path $data $file) -Value "preserve-$file" -Encoding utf8
}
$dataHashes = Get-ChildItem $data | Get-FileHash
function CheckData {
    foreach ($item in $dataHashes) { Check ((Get-FileHash -LiteralPath $item.Path).Hash -eq $item.Hash) "User data retained: $([IO.Path]::GetFileName($item.Path))" }
}
Run $OldInstaller "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$install`" /TASKS=desktopicon /LOG=`"$EvidenceDirectory/install.log`""
Check ((Get-FileHash "$install/Aurora.exe").Hash -eq (Get-FileHash $OldPayload).Hash) 'First installation payload matches'
Check (Test-Path $key) 'Uninstall registration present'
Check ((Test-Path $shortcut) -and (Test-Path $desktop)) 'Start menu and desktop shortcuts present'
$shell = New-Object -ComObject WScript.Shell
Check ($shell.CreateShortcut($shortcut).TargetPath -eq "$install\Aurora.exe") 'Shortcut targets installed executable'
CheckData
Run $NewInstaller "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$EvidenceDirectory/upgrade.log`""
Check ((Get-FileHash "$install/Aurora.exe").Hash -eq (Get-FileHash $NewPayload).Hash) 'Upgrade reused prior path and installed new payload'
Check ((Get-ItemProperty $key).DisplayVersion -eq (Get-Item $NewPayload).VersionInfo.ProductVersion.Split('+')[0]) 'Upgrade updated displayed version'
CheckData
New-Item -ItemType Directory -Force "$EvidenceDirectory/client-smoke" | Out-Null
Copy-Item -LiteralPath $NewPayload -Destination "$EvidenceDirectory/client-smoke/download-fixture.exe"
Run "$install/Aurora.exe" "--more-functions-smoke `"$EvidenceDirectory/client-smoke`""
Check (!(Test-Path "$EvidenceDirectory/client-smoke/error.txt") -and (Test-Path "$EvidenceDirectory/client-smoke/checks.json")) 'Installed client update/menu smoke completed'
Run $NewInstaller "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$EvidenceDirectory/reinstall.log`""
Check ((Get-FileHash "$install/Aurora.exe").Hash -eq (Get-FileHash $NewPayload).Hash) 'Same-version repair retained payload'
CheckData
Run "$install/unins000.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$EvidenceDirectory/uninstall.log`""
# Inno's uninstaller runs a temporary child after the original launcher exits.
for ($i=0; $i -lt 60 -and (Test-Path "$install/Aurora.exe"); $i++) { Start-Sleep -Milliseconds 500 }
Check (!(Test-Path "$install/Aurora.exe")) 'Uninstall removed application'
Check (!(Test-Path $key)) 'Uninstall removed registration'
Check (!(Test-Path $shortcut) -and !(Test-Path $desktop)) 'Uninstall removed shortcuts'
CheckData
$observations = foreach ($item in (Get-Content $Baseline -Raw | ConvertFrom-Json)) {
    [pscustomobject]@{ Path=$item.Path; BeforeVersion=$item.Version; AfterVersion=(Get-Item -LiteralPath $item.Path).VersionInfo.ProductVersion; Unchanged=((Get-FileHash -LiteralPath $item.Path).Hash -eq $item.Sha256) }
}
# Baseline observations are separate from installer checks: another session or
# the user may use the application's manual updater while this test is running.
$observations | ConvertTo-Json | Set-Content "$EvidenceDirectory/existing-version-observations.json"
$existingProcesses | ForEach-Object { [pscustomobject]@{Id=$_.Id;Path=$_.Path;StillRunning=($null -ne (Get-Process -Id $_.Id -ErrorAction SilentlyContinue))} } | ConvertTo-Json | Set-Content "$EvidenceDirectory/existing-process-observations.json"
$checks | ConvertTo-Json | Set-Content "$EvidenceDirectory/checks.json"
"Passed $($checks.Count) checks"
