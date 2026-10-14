<!-- aurora-prompt-trim-deploy:start -->
## 当前网关：提示精简（2026-10-14）

current已切换到`aurora-gateway-upload-prompt-trim-20261014-32b7072`，服务端执行/记忆提示已生效。完整包摘要、运行进程、health和新旧协议通过；账号/账本/provider、5284→5286、Nginx及更新清单保持。本机仍1.0.2，服务器客户端包仍1.0.4。备份、验证及未进行收费采样等限制见[提示精简部署](prompt-structure-verification.md#提示精简服务器部署2026-10-14)。当前状态以本节为准，下方为之前发布时的记录。
<!-- aurora-prompt-trim-deploy:end -->

<!-- aurora-desktop-organization-release:start -->
## 当前配套整理版本（2026-10-14）

网关current为`/opt/aurora-gateway/releases/aurora-gateway-upload-desktop-organize-20261013-6b17-v104`，源码main ca1d247，与已发布Windows 1.0.4配套。服务/health及原5284→5286入口正常，账号/账本/provider及配置摘要保持；422项回归和隔离真实供应商协议/风格流程验证通过。本机仍1.0.2，生产账号额度耗尽未调整。精确发布、备份、真实验证限制与新旧协议配套回退见[配套发布验证](desktop-organization-release-verification.md)。此记录优先于下方历史部署路径；后续提示精简未部署。
<!-- aurora-desktop-organization-release:end -->
# Aurora账号与DeepSeek网关

<!-- aurora-gateway-invalid-request:start -->
## 当前网关与1.0.2聊天400修复（2026-10-13）

用户确认后`current`已切换为`aurora-gateway-upload-invalid-request-20261013-e7c2`，采用已提交main 91f6417完整网关，支持现用1.0.2的`soul`人格字段。415项回归、原DPAPI会话、同版本客户端Protocol真实light回复与9579 Token实际结算/预留0通过；数据及Nginx/credentials/更新清单摘要保持，仍为5284代理/5286业务回环。下方旧current说明属于历史；具体发布、证据、备份及回退限制见[聊天400验证](gateway-invalid-request-verification.md)。
<!-- aurora-gateway-invalid-request:end -->
<!-- aurora-manual-update-host:start -->
## 当前回环入口与手动更新（2026-10-13）

客户端1.0.2更新包已发布自有服务器，只有「更多功能→更新」触发。既有SSH隧道仍连接服务器127.0.0.1:5284；此端口现由独立Nginx提供静态更新并代理原HTTP业务，网关业务进程改在127.0.0.1:5286。业务二进制、持久数据和原80/443配置保持；健康、鉴权、Origin限制及完整下载实测通过。服务重启后网站需重新登录。部署配置、受保护备份与恢复命令集中见[更多功能与更新验证](more-functions-verification.md#自有服务器部署)；下方历史记录中的5284业务监听以此现状为准。
<!-- aurora-manual-update-host:end -->

<!-- aurora-all-features-release:start -->
## 当前全功能正式服务（2026-10-13）

`current`现指向`aurora-gateway-upload-all-features-20261013-6059aa6`，Windows两包同步；记忆候选/模型规格/完整对话与全部此前已完成接口已上线。服务active、health正常，只监听回环5284；原账号/额度/provider数据保持，原DPAPI凭据认证通过。真实记忆保存、跨进程询问、更正、遗忘与代码排除已采样通过。受保护备份、实际用量、部署脚本和验收限制见[全功能正式发布](all-features-release-verification.md)。下文旧发布路径及未部署说明保留为历史，不代表当前服务。
<!-- aurora-all-features-release:end -->

<!-- aurora-memory-library:start -->
## 对话长度与记忆候选

记忆库候选版取消固定输入/对话/回复长度、工具历史窗口和16384输出Token。服务用GET /models查询当前deepseek-flash的context_window/max_output_tokens，按模型最大输出及实际账户余额预留，模型拒绝窗口过长或返回length时不执行不完整计划；模型规格不可用时不猜测回退、不发起付费请求。官方接口见[模型元数据](https://api-docs.deepseek.com/api/list-models/)及[输出参数](https://api-docs.deepseek.com/api/create-chat-completion/)。

user_memory_available/user_memory仅为可选协议字段，旧客户端不发送且服务器答复不加memory_changes。Engine验证当前用户原话的记忆候选，实际写入只在客户端。Auth/admin的4096字节限制、额度/并发/速率、工具参数/解码/身份与操作超时保持。未知计费仍按预留保守扣额；取消固定输出后预留可能更大。候选在artifacts/memory-library/gateway，未由此任务部署到current；需配套完整客户端。复验及保留项见[记忆库验证](memory-library-verification.md)。
<!-- aurora-memory-library:end -->

<!-- aurora-unified-release:start -->
## 当前正式网关（2026-10-13）

current已切换到aurora-gateway-upload-unified-20261013-ee8586f，持续任务/browser/visual新协议、恢复密码接口及API key端点均已启用；服务active、health正常，仍只监听服务器回环5284。Windows正式包同步更新，用户重新登录后的原账号连接通过。个人网页API keys可创建/复制/撤销；账号与key共享真实额度并分别记来源。部署入口scripts/server/deploy-release.sh、受保护备份、客户端替换脚本及实际模型证据集中见[统一正式版验证](unified-release-verification.md)。下文未部署/未配置及旧路由说明属于历史阶段，不代表当前状态。
<!-- aurora-unified-release:end -->

<!-- aurora-api-key-login:start -->
Windows客户端API key与双登录入口的当前源码、候选、验证及服务器待同步状态见[API key与登录验证](api-key-login-verification.md)。本次候选未部署生产，下面旧账号入口描述仍对应原服务器版本。
<!-- aurora-api-key-login:end -->

## 2026-10-13 Flash思考与图片输入

当前Windows客户端声明 `desktop_creation_available=true`，发布19个原生工具及自编组件动作；旧客户端维持13个工具。HTTP规划请求上限4MiB，最多4张128KiB JPEG实际缩略图；图片不放在工具文本/持久上下文中。两个档位固定 `deepseek-flash`，light=`low`、pro=`max`，当前客户端开启思考并以绑定额度身份的临时密文完成工具续接。旧provider配置保留密钥，读取路由规范化Flash，网站路由字段只读。

服务已切换到 `/opt/aurora-gateway/releases/aurora-gateway-desktop-create-20261013-max`，旧client-entry发布保留可回退；service active、health ok，候选Gateway/Protocol/Core摘要与线上一致。原账号、账本和provider文件保持；网页登录因重启需重新登录。实际供应商已配置，两档真实图片识别、组件编写及实际交互通过；max思考独立300秒截止，其他请求90秒，失败/取消清理额度预留。完整自动选图/主体布局需实桌验收。入口、来源、模型文档及功能/解耦证据见[自制桌面验证](desktop-create-verification.md)。


## 当前交付

2026-10-12部署到`ubuntu@111.229.103.70`，SSH私钥使用本机`C:/Users/jacky/.ssh/nuxusaurora.pem`，沿用已有known_hosts校验。`aurora-gateway.service`已启用并运行，独立账户`aurora-gateway`，只监听服务器`127.0.0.1:5284`。本机SSH隧道转发到`127.0.0.1:5284`；服务器原有80/443服务没有修改。

已签发自用令牌`aurora-self`：90天有效期，light/pro权限，100万输入+输出token额度。额度是Aurora网关账本中的上限，不代表已购买DeepSeek余额。令牌不展示在聊天或命令行，CurrentUser DPAPI加密保存在`%LOCALAPPDATA%/AuroraGatewayControl/issued-09bf12652fba41829eac0c506d7431e3.bin`。管理密钥单独加密在同目录`admin-key.bin`；均不在仓库。

服务端目前**没有DeepSeek API Key**，真实模型调用未验证。本机没有网关配置时提示账号入口，**不再回退Codex**。正式发布必须包含 `Aurora.Tools.dll`、Protocol/Core DLL及更新deps，不能只替换Aurora.dll。2026-10-13当前服务器及两端用户名密码登录证据见[管理员密码登录验证](admin-password-login-verification.md)，桌面发布/WPF证据见[账号登录验证](account-login-verification.md)，工具迁移和范围见[原生工具验证](native-tools-verification.md)。

当前客户端发送 `local_tools_available=true`、`native_tools_available=true`，网关发布Protocol的13个具名JSON工具；工具回路由GatewayPlanner调用Aurora.Tools执行，实际结果返回后继续规划。最多8轮、每轮4调用、上下文总长65536字符，HTTP上限1MiB；每次供应商响应独立结算，无Codex工具模型费用。旧客户端未声明原生能力时保持原协议，新客户端拒绝旧 `use_local_tools`。按次确认、独立进程取消和工具范围以 [RUNBOOK](../RUNBOOK.md#aurora工具与操作确认) 为准；没有运行时的旧客户端仍只接收组件计划。

## 隧道复用与故障检查

`scripts/gateway.ps1 -Action Connect`会核验5284监听进程的SSH可执行路径、完整目标用户名/服务器、SSH端口、私钥路径及精确回环转发。正确隧道直接复用，`%LOCALAPPDATA%/AuroraGatewayControl/tunnel.pid`缺失、过期或损坏时重新登记真实PID；PID文件本身不证明进程归属。Connect/Disconnect通过当前Windows用户的命名互斥量串行执行，避免连续双击在尚未监听时创建两个SSH进程。新建隧道通过监听归属与health后才登记PID，失败只清理本次新建进程；既有连接保留。Disconnect只停止已记录且参数完整匹配的隧道。

真正的端口冲突会报告进程名称和PID；脚本不会结束该进程或改用其他端口。可只读诊断：

```powershell
Get-NetTCPConnection -LocalPort 5284 -State Listen | Select-Object LocalAddress,LocalPort,OwningProcess
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Status
```

2026-10-13修复验证：检查时5284归属正确的Aurora SSH进程（PID18004），health为ok；旧脚本在隔离的“正确监听/PID缺失”场景复现用户同一报错，原报错时PID文件状态未留存。16项脚本回归通过，覆盖PID恢复、真实冲突、错误目标/转发/端口/可执行文件/私钥、失败清理、安全断开及两个独立进程并发Connect只创建一次。真实`打开Aurora管理.cmd`退出0，复用PID18004并打开首次管理员设置，`/admin/`返回HTTP200。未创建管理员或填写密码，未变更生产部署；provider_configured仍为false。

在`win/`运行回归检查（模拟进程/SSH/HTTP，存储隔离，不碰真实隧道）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\GatewayScriptChecks.ps1 -OutputDirectory "$env:TEMP\aurora-gateway-script-checks"
```

解耦复查通过（管理启动器→gateway.ps1→Windows进程/SSH/HTTP）：检测、命名锁、PID元数据和新进程失败清理由脚本拥有，锁与进程句柄在finally释放；Connect/Disconnect共用归属验证。DPAPI管理认证与网站账号认证保持原契约，Core/工具/客户端状态未新增依赖。真实新建/断开未执行，以保持当前连接；对应生命周期由隔离测试验证。

## 管理网站

管理员网站已部署在同一网关，浏览器访问本机`http://127.0.0.1:5284/admin/`。双击根目录`打开Aurora管理.cmd`建立SSH隧道并打开用户名/密码登录。首次无管理员时打开受SSH授权的首位管理员设置，由使用者自行设置账号密码；以后不再自动登录。首次登录、退出后、隧道中断或服务重启后，也可在项目根目录运行：

```powershell
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Connect
powershell -NoProfile -File .\scripts\gateway.ps1 -Action Admin
```

Admin从本机DPAPI读取独立维护凭据，只查询是否需要首次设置。普通打开页面使用AccountStore用户名/密码验证管理员角色，发放8小时、HttpOnly、SameSite=Strict内存Cookie；写操作校验Origin和CSRF，退出/重启失效。密码重置、停用或降权使旧Cookie失效。首次设置仅在无管理员时申请30秒一次性SSH票据，片段立即清除；兑换的10分钟Cookie只准创建首位管理员，不准读取密钥/账本/账号。没有默认账号密码。旧Bearer维护脚本继续兼容，凭据和DeepSeek密钥不进入浏览器。

首位管理员默认仅用于网站；在「用户账号」选择自己的「关联额度」并绑定已有`aurora-self`后，同一用户名和密码可登录客户端。管理员可不关联额度，网站权限不受桌面额度到期/撤销影响；最后一位启用管理员不可停用或降权。界面/验证/部署和剩余条件见[管理员密码登录验证](admin-password-login-verification.md)。

「模型与密钥」配置DeepSeek Key及light/pro模型。密钥留空表示保留；保存后清空输入，查询接口不返回原文；清除有确认。配置原子保存到服务账户0600的provider.json，立即用于新请求，进行中的请求使用开始时快照。「访问令牌」签发额度/有效期/档位令牌，原文只显示一次，可复制；撤销有确认。「用户账号」创建桌面用户名/密码并关联现有额度，也可重置密码、停用或启用。用户可在客户端登录页自行注册，管理员可在账号或令牌行点击「调整额度」保存总上限，不能低于已用与预留，不更换绑定/有效期/档位或重置历史。密码只保存哈希，不返回或回填；重置/停用使该账号全部登录状态失效。首次管理员由SSH授权设置，没有默认密码；自助注册只创建普通账号；原始令牌仅作旧脚本兼容。

「使用概览」显示真实累计扣额、有效令牌剩余额度、当前预留和服务配置状态。「请求记录」保存最近500次结算的令牌ID、UTC时间、档位/模型、结果、输入/输出及扣额，不保存提示词、回复或密钥。可信usage标为已确认，取消/中断/无可靠usage时标为保守扣额；记录淘汰不减少累计额度。近7天图表只汇总当前保留记录，不能当作无限历史。每20秒刷新，可手动刷新；离线报错，旧数据保留更新时间。零记录显示明确空状态，不填充示例数据。网关额度不等于供应商余额。

界面源为`src/Aurora.Gateway/Admin/`（HTML/CSS/JS/SVG内嵌资源，无前端依赖）；`logo.svg`为中心正六边形及相隔120°的三个小三角，登录页、导航和浏览器标签共用，按正方形等比缩放。`AdminSite.cs`组合端点，`AdminAccess.cs`网站会话/首次设置，`AccountStore.cs`共享密码/角色/认证版本，`ProviderSettings.cs`配置，`TokenLedger.cs`用量。实际浏览器、部署与解耦检查见[管理网站验证](gateway-admin-verification.md)。

## 客户端账号登录

点击桌面Aurora标志展开聊天记录，顶部点「账号」，或右键标志→「账号登录…」，默认浏览器先打开`/client/?request=…`个人客户端网页。网页已登录时显示账号与额度，点「使用此账号连接 Aurora」确认；未登录自动进入绑定此次请求的认证页，输入用户名/密码并点「登录并返回 Aurora」，也可切换「注册账号」并确认密码。客户端接收结果并显示账号与实际剩余额度，网页随后回到个人页。桌面账号窗口不收密码，仍可修改服务器地址后「打开网页」重试。外部地址要求HTTPS，本机地址允许HTTP；当前自用SSH隧道地址为`http://127.0.0.1:5284/`。用户名3至32位英文字母、数字、点、下划线或连字符，密码10至128个字符。

直接访问`http://127.0.0.1:5284/auth/login`可独立登录/注册，随后进入`/client/`个人网页。新注册账号为非管理员，拥有独立0 Token额度、light/pro档位、365天有效期；可登录/连接桌面，获得可用额度后才能执行AI请求。管理员在「用户账号」对应行→「调整额度」设置总上限即可，历史用量保留；不会借用已有aurora-self额度。注册每真实来源每小时最多5次尝试，全服务100次，账号与账本各上限1000。用户名重复提示直接登录；无自助找回密码邮件，请联系管理员重置。

个人网页显示用户名、可用/总/已用/预留额度、档位及到期日；刷新读取当前账本。从Aurora打开的页面显示确认连接按钮；直接访问`/client/`时，「连接桌面客户端」展开从Aurora「账号」发起的步骤，不安装系统URL协议或伪造连接状态。确认或登录/注册后，结果先返回回环端口，再自动进入个人网页；桌面是否保存成功以原生窗口为准。ClientAccess的8小时内存Cookie为HttpOnly/SameSite Strict，个人网页不持有桌面Bearer；密码/角色/停用/额度撤销后会话失效，退出只撤销本网页会话，重启需重新登录。注册/登录要求同站Origin；确认连接及退出还要求个人会话CSRF。

窗口调用`POST /v1/browser-login/start`后打开个人页；`GET /client/session`读取自己的账号。已登录确认走`POST /client/desktop`（只有request_id，身份来自受验证Cookie）；未登录走`GET /auth/desktop`与`POST /auth/desktop/login`或register。两条路径共用单次授权码发布，回环回调只包含code/state，客户端`POST /v1/browser-login/exchange`凭S256 verifier换取会话。授权五分钟、授权码一分钟单次，HTTP操作15秒，整个等待至多五分钟；关闭/取消释放随机本机回调端口，过期网页提示重新打开。密码只交AccountStore，凭据不进浏览器地址、聊天或模型；不发模型请求、不扣额度。认证成功后先创建候选规划器、原子保存DPAPI登录凭据/用户名/有效期，再发布连接；失败/取消保持原配置，已收到但未采用凭据尽力撤销。

登录凭据最多30天且不超过额度有效期，每账号最多5份，重启恢复；到期需重新登录。请求进行中不允许更换连接。等待浏览器时可「取消登录」，然后「退出登录」调用`POST /v1/logout`撤销当前凭据，成功后删除本机配置并停止AI请求，不删除聊天/上下文；服务器不可达时保留配置并报错。旧`POST /v1/login`和加密令牌脚本配置继续兼容。浏览器认证与管理员网站会话分开，桌面登录不授予管理员权限。

源文件为桌面`BrowserAccountLogin.cs`（回环监听/浏览器/取消）、`GatewayConnectionWindow.xaml/.cs`（窗口）、`MainWindow.GatewayConnection.cs`（空闲发布）、`GatewaySettings.cs`（DPAPI/原子写入）；Protocol的`BrowserLoginProtocol.cs`（HTTP/PKCE/个人页URI）和`AccountProtocol.cs`（结果/退出）；Gateway的`BrowserLoginStore.cs`、`BrowserLoginSite.cs`、`Auth/`（授权/登录注册及个人页）、`ClientAccess.cs`（个人网页会话与命令校验）、`AccountStore.cs`（账号/注册/会话）和`TokenLedger.cs`（独立零额度与调整）。独立验收：`Aurora.exe --connection-smoke <独立输出目录>`与`dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <独立构建目录> -- <独立检查目录>`；浏览器完整合成账号模式`ClearDesk.GatewayChecks.dll --browser-preview <独立目录>`会写endpoint.txt及auth-url.txt，可先独立网页登录再打开auth-url验证确认连接，或直接打开验证未登录路径；认证后写不含凭据的browser-result.json。测试只能使用新的独立目录，不能复用上次写入的数据或指向生产数据。最新部署与入口证据见[客户端网页入口验证](client-entry-verification.md)，原注册基线见[浏览器登录验证](browser-login-verification.md)。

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

单进程账本持有文件锁，原子保存；账本或账号文件损坏/被其他实例锁定时拒绝启动，不自动清空。账号使用哈希密码与可撤销会话，注册关联独立零额度；只适用于自用单实例，不提供多实例数据库、充值、商业结算或找回密码邮件。

## 服务端路径与配置

| 路径 | 用途 |
|---|---|
| `/opt/aurora-gateway/current` | 当前发布软链接，独立Linux x64自包含.NET10产物 |
| `/opt/aurora-gateway/releases/aurora-gateway-upload-registration-20261013-f21a` | 当前公开注册/个人网页/浏览器客户端认证/两端密码/原生工具发布；旧版本保留供回退 |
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
