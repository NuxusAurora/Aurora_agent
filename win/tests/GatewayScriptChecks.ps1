param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$GatewayScript,
    [string]$ConcurrencyWorkerRoot
)
$ErrorActionPreference = 'Stop'
if (-not $GatewayScript) { $GatewayScript = Join-Path $PSScriptRoot '../scripts/gateway.ps1' }
$originalLocalData = $env:LOCALAPPDATA
$checkRoot = if ($ConcurrencyWorkerRoot) { $ConcurrencyWorkerRoot } else { Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ([Guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Path $checkRoot -Force
$sshPath = (Microsoft.PowerShell.Core\Get-Command ssh).Source
$checkKey = Join-Path $checkRoot 'test key.pem'
if (-not $ConcurrencyWorkerRoot) { [IO.File]::WriteAllText($checkKey, 'synthetic key; no SSH calls are made') }
$passed = 0

# Exercise the public script actions with isolated storage and mocked OS/network boundaries.
function Get-NetTCPConnection {
    param($LocalAddress,$LocalPort,$State,$ErrorAction)
    if ($global:auroraGatewayCheck.WorkerRoot) {
        if (Test-Path -LiteralPath (Join-Path $global:auroraGatewayCheck.WorkerRoot 'listener.txt')) {
            $global:auroraGatewayCheck.Processes[5678] = New-CheckProcess 5678
            [pscustomobject]@{OwningProcess=5678;LocalAddress='127.0.0.1'}
        }
    } else { $global:auroraGatewayCheck.Listeners }
}
function Get-CimInstance {
    param($ClassName,$Filter)
    $processId = [int]([regex]::Match($Filter, '\d+').Value)
    $global:auroraGatewayCheck.Processes[$processId]
}
function Get-Command {
    param($Name)
    if ($Name -eq 'ssh') { [pscustomobject]@{Source=$global:auroraGatewayCheck.SshPath} }
    else { Microsoft.PowerShell.Core\Get-Command $Name }
}
function ssh {
    $global:LASTEXITCODE=0
    $global:auroraGatewayCheck.SshCalls++
    if ($global:auroraGatewayCheck.WorkerRoot) { [Threading.Thread]::Sleep(750) }
    ('a' * 43)
}
function Invoke-RestMethod {
    param($Uri,$Method,$Headers,$TimeoutSec,$ContentType,$Body)
    if ($global:auroraGatewayCheck.HealthFails) { throw 'synthetic unavailable gateway' }
    if ($Uri -like '*/health') { [pscustomobject]@{status='ok';provider_configured=$false} }
    else { [pscustomobject]@{needs_setup=$false} }
}
function Start-Sleep { param($Milliseconds) }
function Start-Process {
    param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
    $global:auroraGatewayCheck.Starts++
    if ($FilePath -like 'http*') { return }
    if ($WindowStyle -ne 'Hidden') { throw 'SSH must start hidden' }
    $newProcess = [pscustomobject]@{Id=5678;HasExited=$false}
    $newProcess | Add-Member -MemberType ScriptMethod -Name Refresh -Value {}
    $newProcess | Add-Member -MemberType ScriptMethod -Name Dispose -Value {}
    $global:auroraGatewayCheck.Processes[5678] = New-CheckProcess 5678
    $global:auroraGatewayCheck.Listeners = @([pscustomobject]@{OwningProcess=5678;LocalAddress='127.0.0.1'})
    if ($global:auroraGatewayCheck.WorkerRoot) {
        [IO.File]::AppendAllText((Join-Path $global:auroraGatewayCheck.WorkerRoot 'starts.txt'), "started`n")
        [IO.File]::WriteAllText((Join-Path $global:auroraGatewayCheck.WorkerRoot 'listener.txt'), '5678')
    }
    $newProcess
}
function Stop-Process {
    param($Id,$ErrorAction)
    $global:auroraGatewayCheck.Stopped += $Id
    $global:auroraGatewayCheck.Processes.Remove([int]$Id)
    $global:auroraGatewayCheck.Listeners = @($global:auroraGatewayCheck.Listeners | Where-Object OwningProcess -ne $Id)
}
function New-CheckProcess([int]$processId=1234) {
    [pscustomobject]@{ProcessId=$processId;Name='ssh.exe';ExecutablePath=$sshPath;
        CommandLine=('"'+$sshPath+'" -N -i "'+$checkKey+'" -p 22 -L 127.0.0.1:5284:127.0.0.1:5284 ubuntu@111.229.103.70')}
}
function Assert-Check([bool]$condition,[string]$message) { if (-not $condition) { throw $message } }
function Invoke-Check([string]$name,[scriptblock]$body) {
    $env:LOCALAPPDATA = Join-Path $checkRoot $name
    $null = New-Item -ItemType Directory -Path (Join-Path $env:LOCALAPPDATA 'AuroraGatewayControl') -Force
    $global:auroraGatewayCheck = @{Listeners=@([pscustomobject]@{OwningProcess=1234;LocalAddress='127.0.0.1'});
        Processes=@{1234=(New-CheckProcess)};SshPath=$sshPath;Starts=0;SshCalls=0;Stopped=@();HealthFails=$false;WorkerRoot=$null}
    & $body
    $script:passed++
    Write-Output ('PASS '+$name)
}
function Connect-Check { $null = & $GatewayScript -Action Connect -KeyPath $checkKey }
function Get-CheckPidPath { Join-Path $env:LOCALAPPDATA 'AuroraGatewayControl/tunnel.pid' }
function Expect-Conflict {
    $failure = $null
    try { Connect-Check } catch { $failure=$_.Exception.Message }
    Assert-Check ($null -ne $failure) 'A foreign listener must be rejected even when its PID is recorded.'
    Assert-Check ($failure -match '1234') 'A real port conflict must identify its PID.'
    Assert-Check ($global:auroraGatewayCheck.Starts -eq 0 -and $global:auroraGatewayCheck.Stopped.Count -eq 0) 'Foreign processes must not be started or stopped.'
}
try {
    if ($ConcurrencyWorkerRoot) {
        Invoke-Check 'shared-control' {
            $global:auroraGatewayCheck.WorkerRoot=$ConcurrencyWorkerRoot
            Connect-Check
        }
        return
    }
    Invoke-Check 'reuse-without-pid' {
        Connect-Check
        Assert-Check ($global:auroraGatewayCheck.Starts -eq 0) 'An existing correct tunnel must be reused.'
        Assert-Check ([IO.File]::ReadAllText((Get-CheckPidPath)) -eq '1234') 'Recover the PID from the validated listener.'
    }
    Invoke-Check 'reuse-stale-pid' {
        [IO.File]::WriteAllText((Get-CheckPidPath), '9999')
        Connect-Check
        Assert-Check ([IO.File]::ReadAllText((Get-CheckPidPath)) -eq '1234') 'Replace a stale PID without restarting the tunnel.'
        Assert-Check ($global:auroraGatewayCheck.Starts -eq 0) 'Do not start a second tunnel.'
    }
    Invoke-Check 'reuse-corrupt-pid' {
        [IO.File]::WriteAllText((Get-CheckPidPath), 'not a PID')
        Connect-Check
        Assert-Check ([IO.File]::ReadAllText((Get-CheckPidPath)) -eq '1234') 'A corrupt PID file must not block the correct listener.'
    }
    Invoke-Check 'foreign-process-with-recorded-pid' {
        [IO.File]::WriteAllText((Get-CheckPidPath), '1234')
        $global:auroraGatewayCheck.Processes[1234].Name='other.exe'
        Expect-Conflict
    }
    Invoke-Check 'wrong-ssh-target' {
        $global:auroraGatewayCheck.Processes[1234].CommandLine += '.example'
        Expect-Conflict
    }
    Invoke-Check 'wrong-forwarding' {
        $global:auroraGatewayCheck.Processes[1234].CommandLine = $global:auroraGatewayCheck.Processes[1234].CommandLine.Replace(':5284 ubuntu', ':9999 ubuntu')
        Expect-Conflict
    }
    Invoke-Check 'wrong-ssh-port' {
        $global:auroraGatewayCheck.Processes[1234].CommandLine = $global:auroraGatewayCheck.Processes[1234].CommandLine.Replace('-p 22', '-p 2222')
        Expect-Conflict
    }
    Invoke-Check 'wrong-ssh-executable' {
        $global:auroraGatewayCheck.Processes[1234].ExecutablePath='C:\other\ssh.exe'
        Expect-Conflict
    }
    Invoke-Check 'wrong-ssh-key' {
        $global:auroraGatewayCheck.Processes[1234].CommandLine = $global:auroraGatewayCheck.Processes[1234].CommandLine.Replace($checkKey, 'C:\another key.pem')
        Expect-Conflict
    }
    Invoke-Check 'start-then-reuse' {
        $global:auroraGatewayCheck.Listeners=@()
        Connect-Check
        Connect-Check
        Assert-Check ($global:auroraGatewayCheck.Starts -eq 1) 'Repeated Connect must create exactly one tunnel.'
        Assert-Check ([IO.File]::ReadAllText((Get-CheckPidPath)) -eq '5678') 'Only record the validated newly started listener.'
    }
    Invoke-Check 'failed-new-tunnel-cleanup' {
        $global:auroraGatewayCheck.Listeners=@()
        $global:auroraGatewayCheck.HealthFails=$true
        try { Connect-Check; throw 'Unavailable gateway was accepted.' } catch {
            Assert-Check ($_.Exception.Message -match 'SSH') 'Report the unavailable tunnel.'
        }
        Assert-Check ($global:auroraGatewayCheck.Stopped -contains 5678) 'Stop a new tunnel when connection fails.'
        Assert-Check (-not (Test-Path -LiteralPath (Get-CheckPidPath))) 'Do not leave a PID for a failed new tunnel.'
    }
    Invoke-Check 'failed-reused-tunnel-preserved' {
        $global:auroraGatewayCheck.HealthFails=$true
        try { Connect-Check; throw 'Unavailable gateway was accepted.' } catch {
            Assert-Check ($_.Exception.Message -match 'SSH') 'Report the unavailable tunnel.'
        }
        Assert-Check ($global:auroraGatewayCheck.Stopped.Count -eq 0) 'Do not stop a pre-existing tunnel on failure.'
    }
    Invoke-Check 'disconnect-corrupt-pid' {
        [IO.File]::WriteAllText((Get-CheckPidPath), 'corrupt')
        $null = & $GatewayScript -Action Disconnect -KeyPath $checkKey
        Assert-Check ($global:auroraGatewayCheck.Stopped.Count -eq 0) 'A corrupt PID must never stop a process.'
        Assert-Check (-not (Test-Path -LiteralPath (Get-CheckPidPath))) 'Remove unusable PID metadata.'
    }
    Invoke-Check 'disconnect-foreign-process' {
        [IO.File]::WriteAllText((Get-CheckPidPath), '1234')
        $global:auroraGatewayCheck.Processes[1234].CommandLine += '.example'
        $null = & $GatewayScript -Action Disconnect -KeyPath $checkKey
        Assert-Check ($global:auroraGatewayCheck.Stopped.Count -eq 0) 'Substring target matches must not authorize stopping a process.'
    }
    Invoke-Check 'disconnect-recorded-tunnel' {
        [IO.File]::WriteAllText((Get-CheckPidPath), '1234')
        $null = & $GatewayScript -Action Disconnect -KeyPath $checkKey
        Assert-Check ($global:auroraGatewayCheck.Stopped -contains 1234) 'Disconnect stops only the recorded matching tunnel.'
    }
    Invoke-Check 'concurrent-connect' {
        $workerRoot=Join-Path $checkRoot 'concurrent-workers'
        $null=New-Item -ItemType Directory -Path $workerRoot -Force
        [IO.File]::WriteAllText((Join-Path $workerRoot 'test key.pem'), 'synthetic key')
        $shellPath=[Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $workerArguments=@('-NoProfile','-ExecutionPolicy','Bypass','-File',('"'+$PSCommandPath+'"'),
            '-GatewayScript',('"'+[IO.Path]::GetFullPath($GatewayScript)+'"'),'-OutputDirectory',('"'+$workerRoot+'"'),
            '-ConcurrencyWorkerRoot',('"'+$workerRoot+'"'))
        $workers=@()
        try {
            foreach ($index in 1..2) {
                $worker = Microsoft.PowerShell.Management\Start-Process -FilePath $shellPath -ArgumentList $workerArguments -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $workerRoot "worker-$index.out") -RedirectStandardError (Join-Path $workerRoot "worker-$index.err")
                $null = $worker.Handle
                $workers += $worker
            }
            foreach ($worker in $workers) {
                Assert-Check ($worker.WaitForExit(15000)) 'A concurrent Connect worker timed out.'
                Assert-Check ($worker.ExitCode -eq 0) 'A concurrent Connect worker failed; inspect worker logs.'
            }
            Assert-Check ([IO.File]::ReadAllLines((Join-Path $workerRoot 'starts.txt')).Count -eq 1) 'Two concurrent launches must start exactly one tunnel.'
            Assert-Check ([IO.File]::ReadAllText((Join-Path $workerRoot 'shared-control/AuroraGatewayControl/tunnel.pid')) -eq '5678') 'Concurrent launches must retain the actual listener PID.'
        } finally {
            foreach ($worker in $workers) {
                if (-not $worker.HasExited) { Microsoft.PowerShell.Management\Stop-Process -InputObject $worker }
                $worker.Dispose()
            }
        }
    }
    Write-Output ("$passed gateway script checks passed. Storage: $checkRoot")
} finally {
    $env:LOCALAPPDATA=$originalLocalData
    Remove-Variable -Name auroraGatewayCheck -Scope Global -ErrorAction SilentlyContinue
}
