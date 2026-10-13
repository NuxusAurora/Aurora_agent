# Aurora账号与DeepSeek网关

## 当前交付

2026-10-12部署到`ubuntu@111.229.103.70`，SSH私钥使用本机`C:/Users/jacky/.ssh/nuxusaurora.pem`，沿用已有known_hosts校验。`aurora-gateway.service`已启用并运行，独立账户`aurora-gateway`，只监听服务器`127.0.0.1:5284`。本机SSH隧道转发到`127.0.0.1:5284`；服务器原有80/443服务没有修改。

已签发自用令牌`aurora-self`：90天有效期，light/pro权限，100万输入+输出token额度。额度是Aurora网关账本中的上限，不代表已购买DeepSeek余额。令牌不展示在聊天或命令行，CurrentUser DPAPI加密保存在`%LOCALAPPDATA%/AuroraGatewayControl/issued-09bf12652fba41829eac0c506d7431e3.bin`。管理密钥单独加密在同目录`admin-key.bin`；均不在仓库。

服务端目前**没有DeepSeek API Key**，真实模型调用未验证。本机没有网关配置时提示账号入口，**不再回退Codex**。正式发布必须包含 `Aurora.Tools.dll`、Protocol/Core DLL及更新deps，不能只替换Aurora.dll。2026-10-13当前服务器及两端用户名密码登录证据见[管理员密码登录验证](admin-password-login-verification.md)，桌面发布/WPF证据见[账号登录验证](account-login-verification.md)，工具迁移和范围见[原生工具验证](native-tools-verification.md)。

当前客户端发送 `local_tools_available=true`、`native_tools_available=true`，网关发布Protocol的13个具名JSON工具；工具回路由GatewayPlanner调用Aurora.Tools执行，实际结果返回后继续规划。最多8轮、每轮4调用、上下文总长65536字符，HTTP上限1MiB；每次供应商响应独立结算，无Codex工具模型费用。旧客户端未声明原生能力时保持原协议，新客户端拒绝旧 `use_local_tools`。按次确认、独立进程取消和工具范围以 [RUNBOOK](../RUNBOOK.md#aurora工具与操作确认) 为准；没有运行时的旧客户端仍只接收组件计划。

## 管理网站

管理员网站已部署在同一网关，浏览器访问本机`http://127.0.0.1:5284/admin/`。双击根目录`打开Aurora管理.cmd`建立SSH隧道并打开用户名/密码登录。首次无管理员时打开受SSH授权的首位管理员设置，由使用者自行设置账号密码；以后不再自动登录。首次登录、退出后、隧道中断或服务重启后，也可在项目根目录运行：

```powershell
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Connect
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Admin
```

Admin从本机DPAPI读取独立维护凭据，只查询是否需要首次设置。普通打开页面使用AccountStore用户名/密码验证管理员角色，发放8小时、HttpOnly、SameSite=Strict内存Cookie；写操作校验Origin和CSRF，退出/重启失效。密码重置、停用或降权使旧Cookie失效。首次设置仅在无管理员时申请30秒一次性SSH票据，片段立即清除；兑换的10分钟Cookie只准创建首位管理员，不准读取密钥/账本/账号。没有默认账号密码。旧Bearer维护脚本继续兼容，凭据和DeepSeek密钥不进入浏览器。

首位管理员默认仅用于网站；在「用户账号」选择自己的「关联额度」并绑定已有`aurora-self`后，同一用户名和密码可登录客户端。管理员可不关联额度，网站权限不受桌面额度到期/撤销影响；最后一位启用管理员不可停用或降权。界面/验证/部署和剩余条件见[管理员密码登录验证](admin-password-login-verification.md)。

「模型与密钥」配置DeepSeek Key及light/pro模型。密钥留空表示保留；保存后清空输入，查询接口不返回原文；清除有确认。配置原子保存到服务账户0600的provider.json，立即用于新请求，进行中的请求使用开始时快照。「访问令牌」签发额度/有效期/档位令牌，原文只显示一次，可复制；撤销有确认。「用户账号」创建桌面用户名/密码并关联现有额度，也可重置密码、停用或启用。密码只保存哈希，不返回或回填；重置/停用使该账号全部登录状态失效，不重置历史用量。首次管理员由SSH授权设置，没有默认密码；其他账号由管理员创建；原始令牌仅作旧脚本兼容。

「使用概览」显示真实累计扣额、有效令牌剩余额度、当前预留和服务配置状态。「请求记录」保存最近500次结算的令牌ID、UTC时间、档位/模型、结果、输入/输出及扣额，不保存提示词、回复或密钥。可信usage标为已确认，取消/中断/无可靠usage时标为保守扣额；记录淘汰不减少累计额度。近7天图表只汇总当前保留记录，不能当作无限历史。每20秒刷新，可手动刷新；离线报错，旧数据保留更新时间。零记录显示明确空状态，不填充示例数据。网关额度不等于供应商余额。

界面源为`src/Aurora.Gateway/Admin/`（HTML/CSS/JS/SVG内嵌资源，无前端依赖）；`logo.svg`为中心正六边形及相隔120°的三个小三角，登录页、导航和浏览器标签共用，按正方形等比缩放。`AdminSite.cs`组合端点，`AdminAccess.cs`网站会话/首次设置，`AccountStore.cs`共享密码/角色/认证版本，`ProviderSettings.cs`配置，`TokenLedger.cs`用量。实际浏览器、部署与解耦检查见[管理网站验证](gateway-admin-verification.md)。

## 客户端账号登录

先在管理网站「用户账号」创建账号并关联有效额度。点击桌面Aurora标志展开聊天记录，顶部点「账号」，或右键标志→「账号登录…」。填写服务器地址、用户名和密码，再点「登录」。外部地址要求HTTPS，本机地址允许HTTP；当前自用SSH隧道地址为`http://127.0.0.1:5284/`。用户名3至32位英文字母、数字、点、下划线或连字符，密码10至128个字符。

窗口调用`POST /v1/login`，15秒超时，不发模型请求、不扣额度；认证成功后原子保存DPAPI登录凭据、用户名和有效期，并切换下一次请求的规划器，无需重启。密码不保存、不回填，关闭取消请求；失败/取消保持原配置。登录凭据最多30天且不超过额度有效期，每账号最多5份，重启恢复；到期需重新登录。请求进行中不允许更换连接。「退出登录」调用`POST /v1/logout`撤销当前凭据，成功后删除本机配置并停止AI请求，不删除聊天/上下文；服务器不可达时保留配置并报错。旧加密令牌脚本配置继续读取，可用账号登录替换。

源文件为桌面`GatewayConnectionWindow.xaml/.cs`（窗口及可取消登录）、`MainWindow.GatewayConnection.cs`（入口和空闲切换）、`GatewaySettings.cs`（校验/DPAPI/原子写入）；`App.xaml.cs`组合规划器及HttpClient，Protocol的`AccountProtocol.cs`负责登录/退出HTTP，Gateway的`AccountStore.cs`负责账号。独立验收：`Aurora.exe --connection-smoke <独立输出目录>`，使用合成账号和替换网络，不访问正式配置；证据及解耦检查见[账号登录验证](account-login-verification.md)。

## 安全输入密钥、验证、启用

可在网站输入密钥，也可使用下面的Windows PowerShell隐藏输入，经SSH隧道提交到同一配置存储；不在参数、日志或客户端保存DeepSeek密钥：

```powershell
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Connect
powershell -NoProfile -File .\scripts\gateway.ps1 -Action SetDeepSeekKey
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Status
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Verify -TokenFile "$env:LOCALAPPDATA\AuroraGatewayControl\issued-09bf12652fba41829eac0c506d7431e3.bin"
powershell -NoProfile -File .\scripts\gateway.ps1 -Action ConfigureClient -TokenFile "$env:LOCALAPPDATA\AuroraGatewayControl\issued-09bf12652fba41829eac0c506d7431e3.bin"
```

`Verify`对light和pro各发一次纯问答请求，报告实际usage，不执行桌面动作、不自动重试。上述`ConfigureClient`仅为旧令牌兼容入口；新用户在网站建账号后，通过正式`artifacts/app/Aurora.exe`的「账号」入口登录，同一时间只运行一个正式实例。以后重启电脑或SSH连接中断，再运行`Connect`；`Disconnect`只停止本脚本记录的SSH隧道。此版本没有添加自启动任务。

旧`ConfigureClient`在`%LOCALAPPDATA%/ClearDesk/`写`gateway.json`（地址）和`gateway-token.bin`（DPAPI）；客户端兼容读取。新窗口保存同一份gateway.json中的`endpoint`、`protected_token`（CurrentUser DPAPI密文）、`username`和`session_expires_at`，flush后同目录原子替换，不含密码。缺少配置时提示登录，无效/离线明确失败，不静默改用其他模型；损坏配置可进入窗口重新登录或清除。下面旧脚本仅删除本机配置，**不会撤销服务器会话**，正常退出应使用客户端「退出登录」：

```powershell
powershell -NoProfile -File .\scripts\gateway.ps1 -Action DisableClient
```

随后重启Aurora。此操作保留聊天、组件和档位偏好。

## 令牌管理

```powershell
powershell -NoProfile -File .\scripts\gateway.ps1 -Action List
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Issue -Label self-next -TokenLimit 1000000 -ValidDays 90
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Revoke -TokenId <List返回的ID>
```

Issue只加密保存令牌和显示元数据，默认不覆盖客户端配置；`-EnableClient`可同时启用新令牌。令牌HTTP签发接口仅返回原文一次，服务端只保存SHA256哈希、权限、有效期与用量；客户端令牌不能调用管理接口。管理接口校验真实TCP来源为回环及独立管理密钥，不信任X-Forwarded-For。

每个令牌只允许一个进行中请求，每分钟最多30次；全服务同时最多8次。发起供应商请求前按输入UTF8字节数+格式余量+4096最大输出预留额度，完成后按上游可信usage结算。缺少密钥/请求无效不扣额度；请求已开始后取消、网络中断或缺少可信usage时按预留上限保守计量，重启也结算未结束请求，不重放或假定退款。临近额度上限时，即使通常实际用量较小，也可能因不足以预留而拒绝。

单进程账本持有文件锁，原子保存；账本或账号文件损坏/被其他实例锁定时拒绝启动，不自动清空。账号使用哈希密码与可撤销会话，绑定现有额度；只适用于自用单实例，不提供多实例数据库、充值、商业结算、自助注册或找回密码邮件。

## 服务端路径与配置

| 路径 | 用途 |
|---|---|
| `/opt/aurora-gateway/current` | 当前发布软链接，独立Linux x64自包含.NET10产物 |
| `/opt/aurora-gateway/releases/aurora-gateway-upload-admin-login-20261013-d8c1` | 当前两端密码登录/原生工具不可变发布；旧版本保留供回退 |
| `/opt/aurora-gateway/set-provider-key.py` | 兼容旧SSH输入，调用同一管理配置接口，不再重启服务 |
| `/etc/aurora-gateway/credentials.env` | root/0600，独立管理密钥及初始环境配置 |
| `/var/lib/aurora-gateway/provider.json` | 服务账户/0600，网页写入的密钥与模型快照；不会返回密钥 |
| `/var/lib/aurora-gateway/tokens.json`、`ledger.lock` | 服务账户/0700目录，令牌哈希与账本 |
| `/var/lib/aurora-gateway/accounts.json` | 共享账号密码哈希、管理员角色/认证版本、桌面会话哈希及锁定状态，创建账号后写入；Linux写入为0600 |
| `/etc/systemd/system/aurora-gateway.service` | 专用服务账户、只读系统及限定写目录 |

环境`AURORA_LIGHT_MODEL`/`AURORA_PRO_MODEL`和`DEEPSEEK_API_KEY`仅在provider.json不存在时提供初始值；网页配置优先，清除后不从环境重新恢复旧密钥。`AURORA_DEEPSEEK_URL`仍由部署配置（默认官方HTTPS接口），不允许网页任意改上游地址。当前模型映射light→`deepseek-flash`，pro→`deepseek-v4-pro`；使用非思考模式、JSON输出，不传任意客户端指定模型或系统提示。见[官方模型](https://api-docs.deepseek.com/quick_start/pricing/)和[JSON输出](https://api-docs.deepseek.com/guides/json_mode/)。环境修改需`sudo systemctl restart aurora-gateway`；网页修改无需重启。不输出Environment、provider.json或credentials.env，以免泄露密钥。

当前通过SSH隧道保护传输，没有公网HTTP入口或绑定域名。以后要直接公网访问，必须配置可信HTTPS并**在反向代理禁止转发/admin路径**；本机代理转发会使来源变成回环，不能只依赖网关的TCP来源检查。此次没有配置或修改现有反向代理。

## 桌面能力与边界

`App`读已保存的`AgentVariantPreferences`，请求开始时快照light/pro；忙碌时仍禁止切换。`GatewayPlanner`只返回既有ActionPlan，MainWindow继续调用Controller完整预检和本地执行，反馈真实结果。有界语义上下文单独保存在`ClearDesk/gateway-context/planner-context.json`，不读显示层聊天，不共享Codex上下文，不传令牌/图标路径给模型。

支持问答、既有组件设置及Aurora原生文件/终端/网页/Windows工具。本机工具以当前Windows用户运行，由Aurora按次确认；没有Codex权限继承或自动审核。未知函数/截断/无效参数不交给执行器，失败或拒绝后不接受后续组件写入或伪造成功回复；真实系统事实通过工具读回确认。

## 构建与验收

```powershell
dotnet publish src/Aurora.Gateway/Aurora.Gateway.csproj -c Release -r linux-x64 --self-contained true --artifacts-path <独立构建目录> -o artifacts/gateway
dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <独立构建目录> -o artifacts/gateway-desktop
dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <独立构建目录> -- <独立检查目录>
dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <独立构建目录> -- --settings <已用脚本配置的测试目录>
```

服务实现`src/Aurora.Gateway/`，HTTP契约/客户端`src/ClearDesk.GatewayProtocol/`，桌面适配`GatewayPlanner.cs`和`GatewaySettings.cs`。部署脚本在`scripts/server/`；先上传经过验证的完整Linux发布及三个服务脚本，再以sudo运行install-gateway.sh，只操作其声明的Aurora路径。

网关基础证据见[网关验证](gateway-verification.md)，管理员网站及新增26项检查见[管理网站验证](gateway-admin-verification.md)。
