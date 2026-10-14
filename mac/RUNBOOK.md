# Aurora Mac 运行手册

## 文件与源码入口

- `app/main.cjs`：组合层、Electron 窗口/菜单、限定 IPC、请求取消、账号候选保存后发布。
- `app/domain.cjs`：纯组件、模板布局、批量预检、LRC 解析；组件事务单文件 `desktop.json`。
- `app/gateway.cjs`、`app/streaming.cjs`：Mac身份、S256回环登录、API key、工具回路；不人工截断对话/轮次/字符/输出Token，工具参数/结果和操作超时仍受约束。
- `app/storage.cjs`：原子文件与备份、safeStorage 密文、独立规划上下文。
- `app/tools.cjs`、`app/tool-schema.json`：50个固定JSON工具、路径保护及完整目标确认，目录由Mac协议生成。
- `app/memory.cjs`、`app/tasks.cjs`：Markdown人格/原话记忆、持久任务检查点与中断重观测。
- `app/browser.cjs`、`app/browser-scripts.cjs`：独立浏览器、CDP隔离观察、短期身份、上传/下载及操作后验证。
- `app/widgets.cjs`、`app/layout.cjs`：独立来源/存储/CSP沙箱组件与整批布局避让。
- `app/images.cjs`、`app/visual.cjs`：真实壁纸/图片/独立上传、布局密度、窗口帧与后续验证。
- `app/recovery.cjs`、`app/updates.cjs`、`app/update-helper.sh`：保护备份/账号密码复验，手动更新校验、备份及失败回退。
- `app/platform.cjs`、`app/native.js`：zsh进程组、固定JXA系统适配、请求内窗口/控件身份。
- `ui/`：系统字体、360×44深色输入、向上展开最多440高、light/pro六边形标志、账号、组件、底栏。
- `server/src/`：独立.NET10网关、协议/领域；本轮核实Windows ed65895、b08e284及76bdede后复制独立快照，保留Mac提示/工具、5285及独立数据。模型连接/档位由ProviderSettings/ProviderModels拥有；来源与验证见docs/windows-sync.md。

## 客户端

macOS13+，arm64/x64。旧的1.1.0 ZIP位于artifacts/1.1.0-sync，其中`.command`安装入口可能被macOS隔离策略拦截，不再推荐。实际Mac执行`npm ci && npm run package`会直接生成DMG，打开后把Aurora拖到Applications。升级前本人退出旧版，用户数据保留。对外分发需用户Developer ID签名/公证；ad-hoc不能取代公证。首次安全检查按macOS正常允许打开流程，不关闭Gatekeeper。

源码开发需要 Node.js 22+：在 `mac/` 执行 `npm ci`、`npm start`。`启动Aurora.command` 是源码启动入口。若运行时下载受网络影响，使用已打包 ZIP；不安装历史工具或更改系统代理。

数据位于`~/Library/Application Support/AuroraMac/`：connection.json为safeStorage密文，desktop.json为组件/底栏/模板；chat-history.json显示全文，planner-context.json保留完整独立上下文；archive/新对话归档；soul.md人格、memory.md原话记忆，手工修改每次请求重读；tasks.json任务检查点、browser-tabs.json标签ID/URL；recovery/备份索引、updates/校验候选；preferences.json档位/提醒偏好；lyrics.json真实LRC；workspace/文件/图片/截图。程序、账号、恢复、更新数据不开放给文件工具。浏览器和各组件使用独立persist会话，不导入Windows数据。

点击标志展开记录，「更多功能→登录」选择账号或API key并填写独立Mac网关地址。只接受HTTPS或回环HTTP；账号回传单次码/state，保存凭据不出现在IPC结果。关窗/取消/五分钟超时关闭监听，未提交候选不发布。退出Mac账号不退出网页；退出key连接不撤销个人key。

处理中可以继续输入补充方向，旧请求取消后保留原目标并按最新原话继续；只显示任务活动状态，不展示思考片段。

「开始新对话」先归档后清空活动上下文/显示记录，保留记忆；「任务状态 / 暂停任务 / 继续任务 / 取消任务」管理目标，中断后先观察，不重放旧操作。「恢复」选择目标并验证当前账号密码，key不能替代本人验证。「更新」仅手动检查/下载/安装，登录不触发；默认独立Mac清单`https://111.229.103.70/updates/macos/latest.json`尚未发布，可用`AURORA_MAC_UPDATE_URL`配置自己的HTTPS入口，清单契约见同步记录。

应用菜单可启用 Music/Spotify 读取、打开工作区、取消请求和退出。工具默认按次原生确认；本人在「更多功能→一键批准」确认后，仅本次会话普通操作自动批准并记录风险；敏感/破坏性/不透明终端操作及图片上传仍须逐次确认；所有外部文件、终端、网络、桌面都显示原话和完整参数。辅助功能操作需在系统「隐私与安全性」允许 Aurora 的辅助功能与自动化；截图需屏幕录制。拒绝时报告失败，不尝试另一目标绕过。zsh 不提供 OS 沙箱或提权，取消不回滚已完成效果。Finder显隐会重新加载Finder，不能仅以配置读回证明桌面像素。

## Mac 网关（已部署共享身份模式）

源码独立开发模式需要 .NET 10。未设置共享身份变量时，`server/start.sh`默认回环`127.0.0.1:5285`、数据`~/.local/share/AuroraMacGateway`，不连接或覆盖Windows服务。先设置随机维护密钥，例如`export AURORA_GATEWAY_ADMIN_KEY="$(openssl rand -base64 32)"`，再`sh server/start.sh`。供应商Key仅在服务端配置，客户端没有供应商密钥。

独立开发模式首次管理员设置沿用此服务的维护票据流程：`POST /admin/login-ticket`，Authorization为维护Bearer，取返回`ticket`后打开`/admin/#setup=<ticket>`，票据30秒内有效。已有管理员后用用户名密码登录。共享服务器直接沿用已有Windows管理员账号，不重新设置。注册账号初始0 Token，管理员调整额度后才可运行付费模型。

部署到单独 Linux 服务时，可执行 `dotnet publish server/src/Aurora.Gateway/Aurora.Gateway.csproj -c Release -r linux-x64 --self-contained true -o artifacts/gateway-linux`。只监听回环并用独立SSH隧道，例 `ssh -N -L 5285:127.0.0.1:5285 <自己的服务器>`；不同HTTPS公开入口须限制管理员路由。2026-10-14服务器已部署共享模式，具体入口与回执见下段；独立模式是源码开发可选模式。Windows 的5284服务不支持本客户端的 Mac 平台身份检查。

服务器模式：`aurora-mac-gateway.service`位于111.229.103.70，监听`127.0.0.1:5285`，版本目录`/opt/aurora-mac-gateway/current`，模型/本服务数据为`/var/lib/aurora-mac-gateway`。`AURORA_IDENTITY_URL=http://127.0.0.1:5286/`和服务器内维护凭据启用共享身份。账号、key、额度由Windows进程单独拥有；Mac不读其文件、没有第二套账号/账本。服务器候选自包含，不要求安装额外.NET运行时。

Mac上建立SSH通道：`ssh -N -o ExitOnForwardFailure=yes -i ~/.ssh/nuxusaurora.pem -L 5285:127.0.0.1:5285 ubuntu@111.229.103.70`。私钥必须是本机已授权的SSH身份；不把私钥放进安装包。客户端仍填`http://127.0.0.1:5285/`。端口为服务器回环入口，不提供公网明文5285登录。

共同管理员可从`http://127.0.0.1:5285/admin/`管理共享账号/令牌/额度；原Windows的5284管理页操作同一份额度。Mac页模型编辑只写Mac副本，Windows页模型编辑仍写Windows配置。5284/5285的网页会话由共同身份服务拥有；后端重启后网页可能需要重新登录，既有桌面凭据/个人key保持。

部署源码为`server/deploy-shared.sh`、`server/deploy-shared.py`及`server/aurora-mac-gateway.service`；这是首次部署入口，不能直接重复运行到已有资源。部署持有`/var/lock/aurora-release.lock`，生产基线/摘要、验证和回退边界集中在[共享部署验证](docs/shared-account-verification.md)。未发布Mac更新清单，1.1.0客户端协议兼容；安装入口修复见客户端章节。

## 检查与打包

在 `mac/`：`npm test`、`npm run check`。

独立服务检查：`dotnet run --project server/tests/Aurora.MacGatewayChecks.csproj -c Release -- <空的测试目录>`。所有账号和供应商均为隔离 fixture，不能作为真实 DeepSeek 调用证据。

`npm run preview`默认5296提供界面fixture：mode=chat/account/widget/recovery/update/notice；`AURORA_PREVIEW_PORT`可隔离端口，不执行真实系统操作。

在实际Mac执行`AURORA_MAC_TEST_DATA=<独立空目录> electron scripts/runtime-check.cjs`验证浏览器/CSP/图片（不是系统硬件验收）；同样的隔离环境运行`electron scripts/app-check.cjs`验证主进程状态/插话/会话批准/归档，网关/加密/对话框为fixture。网关界面fixture命令：`dotnet run --project server/tests/Aurora.MacGatewayChecks.csproj -c Release -- --preview <独立空目录>`，只监听5287、模拟供应商，fixture账号仅在测试源码中，不用于生产。

`npm run package`需要Python3/curl；锁定官方Electron44.7.0并校验官方SHASUMS256。Windows构建主机只生成ZIP/.sha256；实际Mac还会对应用做本机ad-hoc签名并以`hdiutil`直接生成DMG/.sha256，同时验证应用签名和DMG。`AURORA_PACKAGE_ARCH`默认arm64（DMG单独命令默认当前Mac架构），可显式选择其他架构；`AURORA_PACKAGE_CACHE`指定任务缓存，`AURORA_PACKAGE_OUTPUT`指定输出（默认artifacts/1.1.0），`PYTHON`可指定解释器。已有ZIP时可在实际Mac执行`npm run package:dmg`只生成DMG。Developer ID签名和Apple公证是独立的正式发布步骤，当前命令不冒充该流程。校验全部app/ui源码、版本、Mach-O、Unix权限、框架链接、ZIP CRC、签名及DMG结构。

真实Mac验收：解压/本机签名/启动；账号登录、取消与重启恢复；短条/展开/缩小/快速反向/减少动画；时钟/小猫及歌曲暂停/停止/LRC；底栏原生图标/拖入/排序/拖出；工作区写读、外部拒绝、zsh取消进程组；辅助功能先列窗口再检查/设置/调用并重检、过期身份拒绝；截图实际PNG。完成前不能把Windows检查当作该验收。
