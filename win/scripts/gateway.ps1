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
switch ($Action) {
    'Connect' {
        if (-not (Test-Path -LiteralPath $KeyPath -PathType Leaf)) { throw '找不到指定SSH私钥。' }
        $adminValue = (& ssh @sshArguments "sudo -n sed -n 's/^AURORA_GATEWAY_ADMIN_KEY=//p' /etc/aurora-gateway/credentials.env") -join ''
        if ($LASTEXITCODE -ne 0 -or $adminValue -notmatch '^[A-Za-z0-9_-]{43,128}$') { throw '无法读取服务端管理密钥。' }
        Protect-Text $adminValue (Join-Path $controlRoot 'admin-key.bin')
        $existing = Get-NetTCPConnection -LocalAddress 127.0.0.1 -LocalPort 5284 -State Listen -ErrorAction SilentlyContinue
        if ($existing) {
            $pidPath = Join-Path $controlRoot 'tunnel.pid'
            if (-not (Test-Path -LiteralPath $pidPath) -or $existing.OwningProcess -notcontains [int]([IO.File]::ReadAllText($pidPath))) { throw '本机5284端口已被其他进程占用。' }
        } else {
            $arguments = @('-N','-o','BatchMode=yes','-o','StrictHostKeyChecking=yes','-o','ExitOnForwardFailure=yes',
                '-o','ServerAliveInterval=30','-o','ServerAliveCountMax=3','-i',('"'+$KeyPath+'"'),'-p',"$SshPort",
                '-L','127.0.0.1:5284:127.0.0.1:5284',"${UserName}@${Server}")
            $tunnel = Start-Process -FilePath (Get-Command ssh).Source -ArgumentList $arguments -WindowStyle Hidden -PassThru
            [IO.File]::WriteAllText((Join-Path $controlRoot 'tunnel.pid'),[string]$tunnel.Id)
        }
        $ready = $false
        for ($i=0;$i -lt 20;$i++) {
            try { $health = Invoke-RestMethod -Uri ($endpoint+'health') -TimeoutSec 2; $ready=$health.status -eq 'ok'; if ($ready) { break } } catch { Start-Sleep -Milliseconds 250 }
        }
        if (-not $ready) { throw 'SSH隧道未能连通网关。' }
        Write-Output ('SSH隧道已连接；DeepSeek已配置：'+$health.provider_configured)
    }
    'Disconnect' {
        $pidPath = Join-Path $controlRoot 'tunnel.pid'
        if (Test-Path -LiteralPath $pidPath) {
            $tunnelId = [int]([IO.File]::ReadAllText($pidPath))
            $process = Get-CimInstance Win32_Process -Filter "ProcessId = $tunnelId"
            if ($process.Name -eq 'ssh.exe' -and $process.CommandLine -like '*127.0.0.1:5284:127.0.0.1:5284*' -and $process.CommandLine -like "*${UserName}@${Server}*") { Stop-Process -Id $tunnelId }
            Remove-Item -LiteralPath $pidPath
        }
        Write-Output '本任务SSH隧道已断开。'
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
