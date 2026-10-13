param(
    [ValidateSet('Connect','Disconnect','Status','Admin','Issue','List','Revoke','Verify','ConfigureClient','SetDeepSeekKey','DisableClient')]
    [string]$Action = 'Status',
    [string]$Server = '111.229.103.70', [string]$UserName = 'ubuntu',
    [string]$KeyPath = "$env:USERPROFILE/.ssh/nuxusaurora.pem",
    [ValidateRange(1,65535)][int]$SshPort = 22,
    [string]$Label = 'self', [long]$TokenLimit = 1000000, [int]$ValidDays = 90,
    [ValidateSet('light','pro')][string[]]$Variants = @('light','pro'),
    [string]$TokenId, [string]$TokenFile, [switch]$EnableClient,
    [string]$ClientData = "$env:LOCALAPPDATA/ClearDesk"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$controlRoot = Join-Path $env:LOCALAPPDATA 'AuroraGatewayControl'
$endpoint = 'http://127.0.0.1:5284/'
New-Item -ItemType Directory -Path $controlRoot -Force | Out-Null
if ($Server -notmatch '^[A-Za-z0-9.-]+$' -or $UserName -notmatch '^[A-Za-z0-9_-]+$') { throw 'SSH目标参数无效。' }
$sshArguments = @('-o','BatchMode=yes','-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=10','-i',$KeyPath,'-p',"$SshPort","${UserName}@${Server}")
function Protect-Text([string]$textValue, [string]$destination) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($textValue)
    try {
        $protected = [Security.Cryptography.ProtectedData]::Protect($bytes, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
        [IO.File]::WriteAllBytes($destination, $protected)
    } finally { [Array]::Clear($bytes,0,$bytes.Length) }
}
function Read-Protected([string]$source) {
    $bytes = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($source),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    try { return [Text.Encoding]::UTF8.GetString($bytes) } finally { [Array]::Clear($bytes,0,$bytes.Length) }
}
function Set-Client([string]$tokenValue) {
    if ($tokenValue -notmatch '^aurora_[A-Za-z0-9_-]{43}$') { throw 'Aurora令牌格式无效。' }
    New-Item -ItemType Directory -Path $ClientData -Force | Out-Null
    # Write credential before enabling the configuration; no plaintext token files.
    Protect-Text $tokenValue (Join-Path $ClientData 'gateway-token.bin')
    $json = @{endpoint=$endpoint} | ConvertTo-Json -Compress
    [IO.File]::WriteAllText((Join-Path $ClientData 'gateway.json'),$json,[Text.UTF8Encoding]::new($false))
    Write-Output 'Aurora网关已配置。重启已包含网关适配器的Aurora后生效。'
}
function Admin-Request([string]$method, [string]$pathValue, $bodyValue = $null) {
    $adminValue = Read-Protected (Join-Path $controlRoot 'admin-key.bin')
    $arguments = @{Uri=($endpoint+$pathValue);Method=$method;Headers=@{Authorization="Bearer $adminValue"};TimeoutSec=15}
    if ($null -ne $bodyValue) { $arguments.ContentType='application/json; charset=utf-8'; $arguments.Body=[Text.Encoding]::UTF8.GetBytes(($bodyValue | ConvertTo-Json -Compress)) }
    try { Invoke-RestMethod @arguments } catch { throw '网关管理请求失败；请检查SSH隧道、管理凭据和请求参数。' }
}
function Test-GatewayTunnelProcess($process) {
    if ($null -eq $process -or $process.Name -ne 'ssh.exe' -or
        $process.ExecutablePath -ne (Get-Command ssh).Source -or -not $process.CommandLine) { return $false }
    # Compare complete arguments, never a substring of a different SSH destination.
    $tokens = @([regex]::Matches($process.CommandLine, '"[^"]*"|\S+') | ForEach-Object { $_.Value.Trim('"') })
    if ($tokens.Count -lt 2 -or $tokens[-1] -cne "${UserName}@${Server}" -or $tokens -cnotcontains '-N') { return $false }
    $expected = @{'-L'='127.0.0.1:5284:127.0.0.1:5284';'-p'=[string]$SshPort;'-i'=$KeyPath}
    foreach ($option in $expected.Keys) {
        $index = [Array]::IndexOf($tokens, $option)
        if ($index -lt 0 -or $index + 1 -ge $tokens.Count -or @($tokens | Where-Object { $_ -ceq $option }).Count -ne 1) { return $false }
        if ($option -eq '-i') {
            try {
                if ([IO.Path]::GetFullPath($tokens[$index+1]) -ne [IO.Path]::GetFullPath($KeyPath)) { return $false }
            } catch { return $false }
        } elseif ($tokens[$index+1] -cne $expected[$option]) { return $false }
    }
    return $true
}
function Get-GatewayTunnel {
    $listeners = @(Get-NetTCPConnection -LocalPort 5284 -State Listen -ErrorAction SilentlyContinue)
    if ($listeners.Count -eq 0) { return $null }
    $matched = $null
    foreach ($ownerId in @($listeners.OwningProcess | Sort-Object -Unique)) {
        $process = Get-CimInstance Win32_Process -Filter "ProcessId = $ownerId"
        if (-not (Test-GatewayTunnelProcess $process)) {
            $processName = if ($process) { $process.Name } else { '未知进程' }
            throw "本机5284端口由${processName}（PID $ownerId）占用，未识别为当前Aurora SSH隧道。请检查该进程或SSH目标；未停止任何进程。"
        }
        if ($null -ne $matched) { throw '本机5284端口存在多个SSH监听进程，无法确定Aurora隧道。' }
        $matched = $process
    }
    return $matched
}
function Invoke-TunnelOperation([scriptblock]$operation) {
    # Serialize repeated launcher clicks, including the interval before SSH starts listening.
    $userId = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $mutex = [Threading.Mutex]::new($false, "Local\AuroraGatewayTunnel-5284-$userId")
    $acquired = $false
    try {
        try { $acquired = $mutex.WaitOne(45000) } catch [Threading.AbandonedMutexException] { $acquired = $true }
        if (-not $acquired) { throw '另一个Aurora隧道操作仍在进行，请稍后再试。' }
        & $operation
    } finally {
        if ($acquired) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}
switch ($Action) {
    'Connect' {
        if (-not (Test-Path -LiteralPath $KeyPath -PathType Leaf)) { throw '找不到指定SSH私钥。' }
        Invoke-TunnelOperation {
            $existing = Get-GatewayTunnel
            $adminValue = (& ssh @sshArguments "sudo -n sed -n 's/^AURORA_GATEWAY_ADMIN_KEY=//p' /etc/aurora-gateway/credentials.env") -join ''
            if ($LASTEXITCODE -ne 0 -or $adminValue -notmatch '^[A-Za-z0-9_-]{43,128}$') { throw '无法读取服务端管理密钥。' }
            Protect-Text $adminValue (Join-Path $controlRoot 'admin-key.bin')
            $pidPath = Join-Path $controlRoot 'tunnel.pid'
            $newTunnel = $null
            try {
                if (-not $existing) {
                    $arguments = @('-N','-o','BatchMode=yes','-o','StrictHostKeyChecking=yes','-o','ExitOnForwardFailure=yes',
                        '-o','ConnectTimeout=10','-o','ServerAliveInterval=30','-o','ServerAliveCountMax=3','-i',('"'+$KeyPath+'"'),'-p',"$SshPort",
                        '-L','127.0.0.1:5284:127.0.0.1:5284',"${UserName}@${Server}")
                    $newTunnel = Start-Process -FilePath (Get-Command ssh).Source -ArgumentList $arguments -WindowStyle Hidden -PassThru
                }
                $ready = $false
                for ($i=0;$i -lt 20;$i++) {
                    if ($newTunnel) {
                        $newTunnel.Refresh()
                        if ($newTunnel.HasExited) { throw 'SSH隧道进程已退出，请检查SSH连接和本机5284端口。' }
                    }
                    $connected = Get-GatewayTunnel
                    $expectedId = if ($newTunnel) { $newTunnel.Id } else { $existing.ProcessId }
                    if ($connected -and $connected.ProcessId -ne $expectedId) { throw 'SSH隧道监听进程已改变，请重新检查连接。' }
                    if ($connected) {
                        try { $health = Invoke-RestMethod -Uri ($endpoint+'health') -TimeoutSec 2; $ready=$health.status -eq 'ok'; if ($ready) { break } } catch { }
                    }
                    Start-Sleep -Milliseconds 250
                }
                if (-not $ready) { throw 'SSH隧道未能连通网关。' }
                # PID is recoverable metadata; write it only after the actual tunnel is validated.
                [IO.File]::WriteAllText($pidPath,[string]$connected.ProcessId)
                Write-Output ('SSH隧道已连接；DeepSeek已配置：'+$health.provider_configured)
            } catch {
                if ($newTunnel) {
                    $newTunnel.Refresh()
                    if (-not $newTunnel.HasExited) { Stop-Process -Id $newTunnel.Id -ErrorAction SilentlyContinue }
                    if (Test-Path -LiteralPath $pidPath) { Remove-Item -LiteralPath $pidPath -ErrorAction SilentlyContinue }
                }
                throw
            } finally {
                if ($newTunnel) { $newTunnel.Dispose() }
            }
        }
    }
    'Disconnect' {
        Invoke-TunnelOperation {
            $pidPath = Join-Path $controlRoot 'tunnel.pid'
            if (Test-Path -LiteralPath $pidPath) {
                $tunnelId = 0
                if ([int]::TryParse([IO.File]::ReadAllText($pidPath),[ref]$tunnelId) -and $tunnelId -gt 0) {
                    $process = Get-CimInstance Win32_Process -Filter "ProcessId = $tunnelId"
                    if (Test-GatewayTunnelProcess $process) { Stop-Process -Id $tunnelId }
                }
                Remove-Item -LiteralPath $pidPath
            }
            Write-Output '本任务SSH隧道已断开。'
        }
    }
    'Status' { Invoke-RestMethod -Uri ($endpoint+'health') -TimeoutSec 5 }
    'Admin' {
        $setup = Admin-Request 'Get' 'admin/setup-status'
        if ($setup.needs_setup) {
            $ticket = Admin-Request 'Post' 'admin/login-ticket'
            if ($ticket.ticket -notmatch '^[A-Za-z0-9_-]{43}$') { throw '首次设置票据无效。' }
            # Only first setup is authorized; the user enters their own password in the page.
            Start-Process ($endpoint+'admin/#setup='+$ticket.ticket)
            Write-Output '已打开首次管理员设置；请自行填写用户名和密码，授权票据未输出。'
        } else {
            Start-Process ($endpoint+'admin/')
            Write-Output '已打开Aurora管理网站，请使用管理员用户名和密码登录。'
        }
    }
    'Issue' {
        $issued = Admin-Request 'Post' 'admin/tokens' @{label=$Label;token_limit=$TokenLimit;valid_days=$ValidDays;variants=$Variants}
        $saved = Join-Path $controlRoot ('issued-'+$issued.info.id+'.bin')
        Protect-Text $issued.token $saved
        if ($EnableClient) { Set-Client $issued.token }
        $issued.info
        Write-Output ('令牌已加密保存：'+$saved)
    }
    'List' { Admin-Request 'Get' 'admin/tokens' }
    'Verify' {
        if (-not $TokenFile) { throw '请用-TokenFile指定Issue保存的加密令牌文件。' }
        $tokenValue = Read-Protected $TokenFile
        foreach ($variant in @('light','pro')) {
            $bodyValue = @{request='仅回答连接成功，不执行任何桌面操作。';variant=$variant;state=@{version=1;revision=0;widgets=@()};
                screen=@{x=0;y=0;width=1600;height=1000};conversation='[]';icon_configuration='';look_configuration='';dock_item_ids=@()}
            try {
                $result = Invoke-RestMethod -Uri ($endpoint+'v1/plan') -Method Post -Headers @{Authorization="Bearer $tokenValue"} -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes(($bodyValue | ConvertTo-Json -Depth 10 -Compress))) -TimeoutSec 105
                if ($null -eq $result.plan -or $null -eq $result.plan.actions -or $result.plan.actions.Count -ne 0) { throw '模型没有返回纯问答计划。' }
                Write-Output ($variant+'真实请求通过；用量：'+$result.used_tokens+' tokens；没有执行桌面操作。')
            } catch { throw ($variant+'真实请求未通过；请检查服务端DeepSeek密钥、余额、模型配置或令牌额度。未执行桌面操作。') }
        }
    }
    'Revoke' {
        if ($TokenId -notmatch '^[a-f0-9]{32}$') { throw '请提供List返回的令牌ID。' }
        Admin-Request 'Delete' ('admin/tokens/'+$TokenId)
        Write-Output '令牌已撤销。'
    }
    'ConfigureClient' {
        if ($TokenFile) { Set-Client (Read-Protected $TokenFile) }
        else {
            $secureToken = Read-Host 'Aurora访问令牌' -AsSecureString
            $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureToken)
            try { Set-Client ([Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)) }
            finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
        }
    }
    'DisableClient' {
        foreach ($name in @('gateway.json','gateway-token.bin')) {
            $pathValue = Join-Path $ClientData $name
            if (Test-Path -LiteralPath $pathValue) { Remove-Item -LiteralPath $pathValue }
        }
        Write-Output '已移除本机网关配置；Aurora的AI请求停止，重新配置令牌后继续。'
    }
    'SetDeepSeekKey' {
        $secureKey = Read-Host 'DeepSeek API Key（只发送到你的服务器）' -AsSecureString
        $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureKey)
        try {
            $keyValue = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
            if ($keyValue -notmatch '^[A-Za-z0-9_-]{16,256}$') { throw 'DeepSeek密钥格式无效。' }
            $provider = Admin-Request 'Get' 'admin/provider'
            $null = Admin-Request 'Put' 'admin/provider' @{key=$keyValue;light_model=$provider.light_model;pro_model=$provider.pro_model}
            Write-Output 'DeepSeek密钥已保存到服务器，新请求立即生效。'
        } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer); $keyValue=$null }
    }
}
