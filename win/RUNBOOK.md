# 运行说明

- 网关本地会话使用`AURORA_LOCAL_SPACE_SESSIONS=true`，默认保留旧在线模式。受保护回环撤销/owner契约、接收器跟随门户重启、候选479/56项检查及安全回退限制见[统一账号](docs/unified-space-accounts.md#本地业务会话与异步撤销--2026-11-02)。不通过旧账本恢复撤销或用量。

- Windows 2.0.26起仅提供Light；Pro专用代码与Office依赖已删除。服务器与官网Setup当前为2.0.27，本机保持2.0.26，用户可主动更新。源码、`--light-only-smoke`、完整候选验收及发布回执见[Light单一客户端](docs/light-only-verification.md)。下方Pro相关记录均为历史，不再提供对应入口。

- 每次任务结果下显示总耗时和实际Token用量并随历史保存；统计口径、源码和 `--task-duration-smoke` / 候选验证入口见[任务统计](docs/task-duration-verification.md)。

- Pro右侧四档黑金拉杆支持过半换档、左侧按钮收起/展开，每个对话独立保存强度。顶部读数、档位风景背景、下方填色、Light隐藏及逻辑/WPF/候选复验入口见[四档机械拉杆](docs/throttle-detents-verification.md)。

- 完全访问权限、输入框右侧五档思考舰船拉杆和标志转速联动的行为、源码、配套网关契约与专项候选验证入口见[权限与拉杆](docs/permission-throttle-verification.md)。

- 审批等待不再显示命令正在执行；确认窗口保持位于主窗口之上。2.0.17 修复与 `scripts/validate-approval-candidate.ps1` 入口见[确认窗口与状态](docs/one-click-approval-verification.md#2026-10-18-确认窗口遮挡与等待状态2017)。

- 本机外部控制接口默认关闭；启用位置、完整能力发现、鉴权、任务/取消及 Python 客户端见[本机控制 API](docs/control-api.md)。独立候选专项为 `scripts/validate-control-api-candidate.ps1`，WPF 探针为 `--control-api-smoke <独立目录>`。

- 安装备份摘要跨PowerShell兼容及`BackupRetentionCompatibilityChecks.ps1`入口见[备份摘要兼容](docs/update-pipeline-verification.md#跨powershell备份摘要兼容2026-10-18)。单独执行保留清理时必须持有`AuroraDeploymentBackups/.candidate.lock`。

- 头像右侧下载图标、静默版本检查与`--quick-update-smoke`入口见[快捷更新](docs/more-functions-verification.md#头像右侧快捷更新2026-10-18)；更新专项统一使用`scripts/validate-update-candidate.ps1`。

- 结果文件/网页链接、右键打开和另存为，以及 `--result-links-smoke` 入口见[结果链接](docs/result-links-verification.md)。

- 主页站主管理入口为 `/portal/manage.html`，源码、隔离测试及备份部署流程见[注册、下载与更新管理](docs/portal-admin-verification.md)。

- Aurora 空间网页登录支持浏览器密码管理器保存/自动填充；定向补丁、浏览器回归、部署状态与兼容边界见[网页密码保存](docs/remember-login-password-verification.md)。

- 「任务与成果」菜单、侧栏卡片和独立窗口已移除，当前入口及验证见[移除记录](docs/remove-work-results-verification.md)。

- 项目展开/收起动画与Pro系统最小化的源码、专项候选验证入口见[项目动效](docs/project-motion-verification.md)。

- 首次模式说明入口、`--mode-introduction-smoke` 及正式候选验证见[Light / Pro 说明](docs/mode-introduction-verification.md)。

- 回答选项与自由输入的源码入口、模型呈现兼容及专项候选验收见[回答选项](docs/reply-choices-verification.md)。

- Windows差分更新、补丁生成和自动完整包回退见[差分验收](docs/delta-update-verification.md)；候选专项入口为`scripts/validate-update-candidate.ps1`，发布打包使用`scripts/package-client-update.ps1`。

- 已验证候选的正式本机安装使用`scripts/install-client-candidate.ps1`；WebView正常收尾、完整稳定备份与14项回归入口见[本机安装流程](docs/update-pipeline-verification.md#正式安装与webview收尾备份2026-10-15)。

- Windows构建计时、持久缓存及同一候选验证/交付入口见[构建缓存与候选复用](docs/update-pipeline-verification.md)。此入口替代下文单文件发布的旧缓存清理说明。

- Pro多项目/多对话、附件及头像设置入口与`--project-smoke`见[项目对话](docs/plans/project-conversations.md)。配置仍在应用根，Pro会话在`pro/conversations/<ID>/`，工作文件使用用户选择的真实项目目录。

- Light/Pro独立数据、角色与验证入口见[模式隔离](docs/light-pro-isolation.md)。新数据分别在`%LOCALAPPDATA%/ClearDesk/light/`和`pro/`，旧根目录数据保留。

<!-- aurora-pro-work:start -->
Pro完整任务/Word、Excel、PPT成果及「更多功能→个性化」的入口、源码、独立复建和验收见[工作能力验证](docs/pro-work-verification.md)。本功能尚未部署网关或替换现用客户端。
<!-- aurora-pro-work:end -->

<!-- aurora-streaming-steering:start -->
客户端1.0.7与配套流式网关已发布；本机1.0.5保持，用户通过「更多功能→更新」手动安装。源码入口、兼容、复建、成功回执与回退见[流式与插话验证](docs/streaming-steering-verification.md)；候选验收入口为 `--streaming-steering-smoke <独立目录>`。
<!-- aurora-streaming-steering:end -->

标准 Windows 安装包入口与复建、数据保留及验证证据见[安装包验证](docs/installer-verification.md)。

公网更新与默认登录入口为 `https://nuxusaurora.cn/`，配置及验证见[域名入口](docs/domain-verification.md)。不依赖用户SSH隧道，登录不显示地址；静默检查版本，用户点击头像右侧下载或「更多功能→更新」才下载安装。旧IP入口保留供旧客户端升级，代理契约见[公网连接验证](docs/public-https-verification.md)。

<!-- aurora-thinking-forward-stop:start -->
AI回复结束后，角块沿原方向停到前方120°/60°对称正位。服务器修复版为1.0.3，本机保留旧版，手动「更多功能→更新→安装并重启」生效。源码为MainWindow.xaml.cs的SettleMarkAsync；`--typing-smoke <独立目录>`检查收尾和打字行为。兼容发布、逐帧证据及安装待验收见[请求同向归位](docs/thinking-forward-stop-verification.md)。
<!-- aurora-thinking-forward-stop:end -->

<!-- aurora-desktop-organization:start -->
## 整理桌面

服务器已发布Windows 1.0.4及配套网关。本机保留1.0.2，展开聊天→更多功能→更新，确认1.0.4后手动“安装并重启”。当前生产账号Token耗尽，AI整理需管理员补充额度。输入“整理桌面”先询问风格，明确后默认壁纸、最近8个可用软件底栏、隐藏图标、习惯组件及任务栏自动隐藏，附加要求优先并汇报实际结果。发布/完整下载证据与回退见[配套发布验证](docs/desktop-organization-release-verification.md)，能力范围见[整理桌面验证](docs/desktop-organization-verification.md)。实际整桌操作由用户更新后验收。
<!-- aurora-desktop-organization:end -->
<!-- aurora-more-functions:start -->
## 更多功能与更新

头像→设置保留更新入口；启动后及每30分钟静默检查公开版本，发现新版时头像右侧显示下载按钮，点击一次下载并安装重启，下载可取消。登录时不自动下载或安装。入口、验证与回退见[更多功能验证](docs/more-functions-verification.md)。
<!-- aurora-more-functions:end -->
<!-- aurora-server-release-workflow:start -->

后续新版本默认仅发布自有服务器，候选使用`artifacts/client-updates/<版本>-<唯一标识>/`，本机现用旧版保持。发布不执行本地部署或重启；用户手动点击更新验收。构建、上传、读回、本机保持及失败处理统一见[服务器发布与旧版更新验收流程](docs/server-release-workflow.md)，优先于下方历史本机正式包发布记录。
<!-- aurora-server-release-workflow:end -->
<!-- aurora-token-reminder:start -->
## Token提醒与整圈展开

个人网页 `/client/#usage` 的「低额度提醒」可保存数额，默认10000 Token，0关闭。低余额气泡显示在Aurora上方，可点「隐藏」；右键Aurora图标→「显示 Token 提醒」恢复，数额变更最多30秒同步。余额为正可继续请求，耗尽后的付费请求仍拒绝；点击标志展开聊天，light/pro均完整旋转一圈。

入口为TokenLedger/ClientAccess、独立 `/v1/token-reminder` / GatewayClient、MainWindow.TokenReminder与DesktopLayer.Popup、MainWindow.MessageExpansion。完整客户端/配套网关候选为 `artifacts/token-reminder/app/` / `gateway/`，未替换正式运行版本；独立复验命令、持久化、实际预览、结算边界与证据集中见[Token提醒验证](docs/token-reminder-verification.md)。
<!-- aurora-token-reminder:end -->


<!-- aurora-idle-hints:start -->
## 空闲小提示

Windows空闲5分钟后显示一条提示，12秒自动收起，点×或开始输入立即隐藏；每次连续空闲只显示一次，轮换新对话省Token、创建小组件及「小提示不会消耗 Token」。全部本地显示，不调用模型。入口`MainWindow.IdleHints.cs`/`IdleHintSchedule.cs`，候选`artifacts/idle-hints/app/Aurora.exe`；`--idle-hints-smoke`、53项检查、实际预览和桌面挂载保留项见[空闲提示验证](docs/idle-hints-verification.md)。本次未替换正式运行包。
<!-- aurora-idle-hints:end -->

<!-- aurora-all-features-release:start -->
## 当前完整正式版（2026-10-13）

现用`artifacts/app/Aurora.exe`、`artifacts/exe/Aurora.exe`与生产网关已同步6059aa6完整功能，包含长期记忆/完整对话与新对话归档、可选恢复、启动与自然停正动效、登录品牌窗、问候与文字选择，以及已有组件/工具/浏览器/账号-key/图表功能。入口、独立复验命令、数据备份和实际运行证据集中见[全功能正式发布](docs/all-features-release-verification.md)；下文「候选」「未部署」仅表示对应任务当时状态。
<!-- aurora-all-features-release:end -->

<!-- aurora-memory-library:start -->
## 对话与长期记忆

输入「记住以后只用中文回答」或明确表达稳定喜好，由模型提取当前用户原话为候选，本机验证/保存。可询问「你记住了什么」，明确说「忘记我对界面的偏好」删除对应记忆。「开始新对话」在本机归档活动对话，不需模型请求；长期记忆与显示记录保留。

源码入口为PlannerConversation/UserMemoryStore/GatewayPlanner、Protocol的UserMemory.cs及网关ProviderModels/GatewayEngine。最新Markdown版本在当前Windows数据根使用soul.md管理人格、memory.md管理长期记忆；原JSON仅作保留迁移来源。对话仍在gateway-context/planner-context.json及gateway-context/archive/；不在agent-workspace，不开放给文件工具。格式、迁移、实时读取与配套更新见[人格与记忆Markdown](docs/soul-memory-md-verification.md)。模型规格每5分钟重新查询/models，不猜固定窗口；长对话超出模型窗口时保留记录并报错。账本额度及工具审批/操作超时保持。

独立候选为artifacts/memory-library/app/Aurora.exe及gateway/，需要配套网关；正式运行版/生产服务尚未由此任务更新。复验命令、数据兼容和实际证据集中见[记忆库验证](docs/memory-library-verification.md)。
<!-- aurora-memory-library:end -->

<!-- aurora-prompt-structure:start -->
## 基础执行提示词

基础执行原则位于`src/Aurora.Gateway/Prompts/execution.md`，管理目标澄清、能力诚实与结果验证；作为服务端内嵌资源，修改后重新构建/部署网关。`GatewayPrompt.Build`统一按请求能力组装基础规则、协议、工具、记忆和人格，`GatewayEngine`只消费结果。soul/memory仍为本机独立文件，不替换服务端执行规则；自定义/空人格不混入固定默认问候。候选为`artifacts/prompt-structure/`，复验与限制见[提示词结构验证](docs/prompt-structure-verification.md)。
<!-- aurora-prompt-structure:end -->

<!-- aurora-selective-recovery:start -->
## 可选恢复

恢复窗口可按文件或设置目标勾选，点「恢复所选」；点「恢复所有」则处理全部记录，两者都验证当前客户端账号密码。桌面配置组整体恢复，未选目标保持待恢复。入口为`RecoveryWindow`与`RecoveryJournal.Choices/RestoreSelectedAsync`；独立完整候选为`artifacts/selective-recovery/app/Aurora.exe`，未替换正式运行包。专项检查、`--recovery-smoke`、日志保护与106/25/2项验证证据见[恢复验证](docs/recovery-verification.md#可选恢复2026-10-13)。
<!-- aurora-selective-recovery:end -->

<!-- aurora-login-chrome:start -->
## 登录窗口标题栏与图标

登录窗口使用深灰标题栏和Aurora品牌标志，三个角块缓慢旋转、中央固定；隐藏/关闭/减少动画停转。标题栏可拖动，顶部关闭取消等待并关窗。入口为`GatewayConnectionWindow.xaml/.cs`与`Assets/AuroraBrand.xaml`，ICO重建用`scripts/New-AuroraIcon.ps1`。独立完整候选为`artifacts/login-chrome/app/Aurora.exe`，未覆盖正在发布的正式包；`--connection-smoke`命令、40项检查、真实窗口和动效证据见[登录标题栏验证](docs/login-chrome-verification.md)。
<!-- aurora-login-chrome:end -->

<!-- aurora-unified-release:start -->
## 当前正式版

持续任务、Aurora独立浏览器、实际截图操作、账号密码恢复、个人API key创建/撤销和账号/key双登录均已部署。正式入口仍为artifacts/app/Aurora.exe和artifacts/exe/Aurora.exe；个人key页为http://127.0.0.1:5284/client/#keys。任务命令为「任务状态 / 暂停任务 / 继续任务 / 取消任务」；恢复仍需账号登录及本人密码。发布脚本、实际验证、受保护备份和版本边界见[统一正式版验证](docs/unified-release-verification.md)。下文候选阶段描述保留为历史记录，以此正式发布记录为准。
<!-- aurora-unified-release:end -->

<!-- aurora-startup-motion:start -->
## 启动动画与欢迎

右端小球和Aurora标志一起展开，深色背景块/圆角边框同步向左延伸。首次显示“欢迎，指挥官。”，后续使用已保存Aurora账号名；输入或操作时让位。源码为`MainWindow.StartupMotion.cs`、`StartupGreetingPreferences.cs`及`App.xaml.cs`组合；独立标记`ClearDesk/startup-welcome.txt`不保存姓名。自包含候选在`artifacts/startup-motion/exe/Aurora.exe`，未替换统一发布任务占用的正式包；动图、`--startup-smoke`及逐帧/生命周期证据见[启动验证](docs/startup-motion-verification.md)。
<!-- aurora-startup-motion:end -->

## 桌面打字动效

Windows桌面输入条的Aurora标志随打字节奏旋转，停输后持续同向减速并直接停到正位；light/pro均支持，思考、模式切换和聊天点击优先。显示层入口为`src/ClearDesk.Desktop/MainWindow.TypingMotion.cs`与`MainWindow.xaml`的独立整体Transform。最新自然停正候选完整包和单文件在`artifacts/typing-natural-stop/`，未覆盖其他任务正在更新的正式包；`--typing-smoke`、复验、预览及生命周期证据见[桌面打字动效验证](docs/desktop-typing-motion-verification.md)。

<!-- aurora-chat-restraint-selection:start -->
## 问候与文字选择

问候、感谢和普通闲聊只回应当前原话；“早上好aurora”回复“早上好，指挥官。”。明确要求建议或操作时保留相应能力。展开聊天后可拖选文字、Ctrl+C或右键复制/全选，正文只读。

源码为`GatewayPrompt.cs`、`MainWindow.xaml`正文和`MainWindow.ChatHistory.cs`滚轮；检查入口为`MessageExpandProbe`、`InputProbe`及GatewayChecks的`ChatReplyChecks`。独立完整客户端/配套网关在`artifacts/chat-restraint-selection/app/`与`gateway/`，未由本任务替换正式版本。真实模型样本、WPF预览、复验命令和发布条件集中见[问候与文字选择](docs/chat-restraint-selection-verification.md)。
<!-- aurora-chat-restraint-selection:end -->

<!-- aurora-api-key-login:start -->
## 登录账号与 API key

右上角「登录」先选「登录账号」或「使用 API key」。账号走浏览器授权并直接使用额度；key在桌面输入后点「登录使用」直接连接。个人网页`/client/#keys`可创建/复制/撤销key，API Key用量分组中的账号请求显示「登录使用」。

入口为`GatewayConnectionWindow`、`GatewaySettings`、Protocol的`ApiKeyProtocol`、网关`ApiKeyStore/GatewayCredentials`及`Auth/client.*`/`usage-source.mjs`。独立客户端/网关候选在`artifacts/api-key-login/app/`与`gateway/`；本次未替换运行版本或部署生产。存储、命令、证据与限制集中见[API key与登录验证](docs/api-key-login-verification.md)，其说明优先于下方旧的账号点击后自动打开网页流程。
<!-- aurora-api-key-login:end -->

## 网页输入动效

登录/注册、个人页与管理页的Aurora标志随输入节奏旋转，快输入加速，停输后在持续同向减速中直接停到正三角形；切换输入框连续衔接，减少动画时静止。独立源码为`src/Aurora.Gateway/Auth/logo-motion.js`，通过`/auth/logo-motion.js`加载。专项命令、浏览器证据和部署状态集中见[网页输入动效验证](docs/logo-motion-verification.md)。

<!-- aurora-agent-loop:start -->
## 持续任务、网页与视觉操作

聊天可使用`任务状态`、`暂停任务`、`继续任务`、`取消任务`。任务检查点独立保存在`ClearDesk/tasks/`，重启后不重放未知操作；网页在Aurora独立浏览器中操作，密码手动输入，上传/下载及窗口输入继续按次确认。操作后必须取得实际读回或新的视觉证据。

源码入口：`TaskJournal.cs`、`GatewayPlanner.cs`、`BrowserTools.cs`/`BrowserScripts.cs`、`VisualDesktopTools.cs`/`IsolatedDesktopTools.cs`、Tools的`InteractionVerification.cs`和Protocol的`InteractionToolCatalog.cs`。独立Windows候选在`artifacts/agent-loop/app/`，单文件在`artifacts/agent-loop/exe/`；配套网关在`artifacts/agent-loop/gateway/`。当前生产入口没有由本任务启用新协议。验收、重建命令和限制集中见[持续任务验收](docs/agent-loop-verification.md)。
<!-- aurora-agent-loop:end -->

客户端控制台：`/client/`保留「用量信息 / API keys / 充值 / 账单」四栏，深蓝灰星点背景带轻微鼠标视差；未接入功能简短标注。用量读取当前账号账本最近500条记录，支持时间/档位筛选及CSV导出。消费额度以Token按天/实际模型堆叠，右上角切换模型/API Key，Key模式标记未接入；三张图可悬停查看日期和数值，无请求明细表。当前预览、图表源码和复验命令见[客户端图表验收](docs/client-charts-verification.md)，初版认证与背景证据见[客户端控制台验收](docs/client-console-verification.md)；该网页改版尚未部署生产。

2026-10-13 旧构建清理后，当前输出和保留范围以[清理记录](docs/cleanup-20261013.md)为准；历史 browser-login/client-entry 候选包及旧 backups 已移除。正式启动仍使用 `启动Aurora.cmd` → `artifacts/app/Aurora.exe`，单文件仍为 `artifacts/exe/Aurora.exe`。

## 自编小组件、壁纸和看图

Aurora现在可自行编写有交互的离线HTML/CSS/JavaScript组件，组件只显示标题与功能，不显示介绍/使用说明。最多6个自编、桌面总数12；支持更新、删除、组件撤销和个人模板。标题改变会切换组件自己的localStorage身份。需Microsoft Edge WebView2 Runtime（多数Windows已安装）；依赖缺失时组件给出明确短反馈。

壁纸流程为真实SFW搜索→下载→确认上传实际缩略图看图→按当前组件数量/尺寸和裁剪分析→确认应用并读回→避开主体、聊天栏和底栏排列。可说“做一个待办小组件，只要标题、待办列表和添加功能”或“找一张适合当前组件的二次元壁纸，避开人物并合理排列”。具名工具和限制以[验证文档](docs/desktop-create-verification.md)为准。Flash统一路由，Aurora-light使用low思考、Aurora-pro使用max思考，两个档位都能接收实际图片。

完整发布入口仍为 `artifacts/app/Aurora.exe`，自包含单文件为 `artifacts/exe/Aurora.exe`；生产网关已更新，本机/服务器账号及额度保持。当前供应商已配置，真实light/low与pro/max均通过图片识别和组件编写/交互验收；max思考最长等待300秒，完整自动壁纸构图仍需实桌验收。代码、实测结果和复现命令集中见[自制桌面验证](docs/desktop-create-verification.md)。


程序：Aurora，嵌入本机 Windows 11 桌面的 Agent，使用紧凑深色对话入口。对话入口、歌词、小猫由本程序原生容器挂载在 Explorer 桌面内；Win+D 后保留，普通软件显示在上方。本机的不可见/黑块问题已经修复，用户确认实际桌面显示和输入正常，详见 [桌面显示修复](docs/desktop-visibility-fix.md)。第一单元范围见 [实施计划](docs/plans/desktop-agent-v01.md)。

## 给使用者

Windows恢复：聊天顶部「恢复」或标志右键「恢复 Aurora 的修改…」，输入当前客户端账号密码验证后逆序恢复，冲突/不可撤销操作逐项报告；结果关闭后重载。候选 `artifacts/recovery-app/Aurora.exe`，旧线上网关尚需更新密码接口；未替换现用包或部署生产。源码入口、日志位置、保护边界与复验集中见[恢复验证](docs/recovery-verification.md)；内核 `src/Aurora.Recovery/` 已封存，未来修改需用户明确授权。
系统任务栏出现和收起时，Aurora输入条、底栏图标与命中层跟随Shell实际边界同帧移动，提前预留12个逻辑像素间距；位置事件立即更新，约60Hz采样补充，无独立追赶动画。按Win打开菜单时直接按任务栏类名查找，避免顶层枚举遗漏导致收起时跳高。底栏重绘沿用当前偏移，聊天记录照常展开。入口为 `DesktopLayer.Taskbar.cs` / `WindowsTaskbar.cs`，App和DockHost显式启用；复验使用 `--taskbar-smoke <独立目录>`，设置 `AURORA_TASKBAR_LIVE_CHECK=1` 可做3000次被动实机采样，出现live-ready.json后由用户用Win键开合。当前发布、3054项实机/53项单文件检查及视觉边界见[任务栏避让验证](docs/taskbar-avoidance-verification.md)。


新壁纸：`artifacts/wallpapers/aurora-mist-blue-v1.png`，雾蓝山景、上部留白，实际1586×992。打开PNG右键“设置为桌面背景”，适配建议“填充”；本次仅生成，当前桌面叠放效果尚待观察。用户要求的旧构建输出已清理，现用`artifacts/app`、最新`artifacts/exe`及browser-login活动输出保留；历史证据不代表当前外观。详情及清单见[壁纸与清理记录](docs/wallpaper.md)。

网关管理员网站：双击根目录`打开Aurora管理.cmd`，通过SSH隧道连接并打开用户名/密码登录`http://127.0.0.1:5284/admin/`，首次自行设置管理员；随后可配置DeepSeek密钥/模型、管理账号权限/额度和查看实际用量。首位管理员关联已有额度后，同一账号可登录客户端。入口/源文件/数据位置/验证命令集中见[网关手册](docs/gateway-runbook.md)，186项检查及浏览器/部署/解耦证据见[管理员密码登录验证](docs/admin-password-login-verification.md)。供应商密钥仅存服务端，网站配置不自动改变本机Aurora接入。

客户端账号登录：点击Aurora标志展开聊天，顶部点「账号」，或右键标志→「账号登录…」，默认浏览器直接打开个人客户端网页。网页已登录时显示账号/额度，点「使用此账号连接 Aurora」确认连接；未登录自动进入登录/注册，成功后回传并进入个人页。本机加密保存后立即用于下一次请求，不调用模型或扣额度。也可直接访问`http://127.0.0.1:5284/client/`；新账号独立0 Token，可登录，由管理员在「用户账号」→「调整额度」增加额度，原用量保持。等待可点「取消登录」再退出已有账号；服务器地址仍可在原生窗口修改后重试。入口、源码与验证命令集中见[网关手册](docs/gateway-runbook.md#客户端账号登录)，最新部署/网页/解耦证据见[客户端网页入口验证](docs/client-entry-verification.md)。

双击项目根目录的 `启动Aurora.cmd`；缺少可执行程序时，脚本自动按当前源码发布为 `artifacts/app/Aurora.exe`。发布后也可以直接双击该程序。需要 .NET 10 桌面运行时及已配置的Aurora网关；供应商密钥仅在服务器。客户端和本机工具不依赖Codex安装、登录、CLI、插件或用量。没有网关配置时明确提示账号入口，不再回退启动Codex。

正常启动后，Aurora 在 Windows 系统托盘显示自身图标；双击图标或右键选择「显示 Aurora」可唤回主窗口，右键「退出」结束应用。Windows 可能根据用户的任务栏设置将图标收入托盘溢出区。源码入口为 `src/ClearDesk.Desktop/TrayIconHost.cs` 和 `App.xaml.cs`。

独立单文件版：直接双击 `artifacts/exe/Aurora.exe`，Windows x64，已包含 .NET 10 桌面运行时，只需复制这个文件。AI 请求仍需通过「账号」登录已配置的 Aurora 网关；本机配置继续保存在 `%LOCALAPPDATA%/ClearDesk`。重建方式见下方「单文件 exe 发布」，产物和运行证据见[单文件发布验证](docs/exe-publish-verification.md)。

历史CLI接入及迁移前证据保留在 [Luna 接入验证](docs/model-luna-verification.md)，不作为当前产品前提。原生工具、确认方式、限制与实际证据见 [Aurora原生工具](docs/native-tools-verification.md)。旧上下文/配置不删除，当前网关语义上下文继续独立持久化。

界面默认是一个 360×44 的深色输入条（WPF 逻辑尺寸），没有标题、状态文字或示例。点击左侧标志，在输入框上方展开已保存的聊天记录，再点一次收起；可用滚轮或右侧细滚动条查看旧消息。记录保留你的原话、回复、每项实际执行结果、澄清、失败和取消；成功回执只在记录里显示。展开后仍可输入，提交或取消保持记录展开，收起不会清空草稿。聊天全文每条消息自动保存，程序重启后恢复；启动仍保持紧凑输入条。

展开后，顶部可选择 Aurora-light（三个三角角块）或 Aurora-pro（六边都有三角形的太阳）。切换时角块用800ms旋转一圈，180ms后另外三个角块依次长出；切回light时反向旋转并收回，中心固定。快速反向从当前形态衔接，关闭Windows动画时直接切换。选择保存到 `%LOCALAPPDATA%/ClearDesk/agent-variant.txt`，重启恢复；保留草稿、聊天和桌面配置。请求期间两项禁用，取消/结束恢复；切换中发起请求立即让位给思考动画。底部输入行28高、上下留白1，28高图标完整显示，整体仍为360×44。界面只显示Aurora名称。未配置网关时提示账号入口，不再调用Codex；配置后档位由App注入GatewayPlanner并在请求开始快照，服务端选择Flash/Pro。账号/额度服务已部署，真实DeepSeek Key尚待用户安全输入，客户端未启用网关。配置、验证、服务端路径及发布依赖集中见[网关运行手册](docs/gateway-runbook.md)，源为src/Aurora.Gateway、src/ClearDesk.GatewayProtocol及桌面GatewayPlanner/GatewaySettings；功能和边界证据见[网关验证](docs/gateway-verification.md)。原有偏好见 [light/pro 验证](docs/agent-variant-verification.md)，动效与预览见 [切换动画验证](docs/variant-motion-verification.md)。

长输入或必要提示放不下一行时，中心六边形每3秒旋转提示；点击后角块以720毫秒反向旋转，记录显示提示全文，长输入换行且可编辑。聊天栏用260毫秒平滑向上展开、向下收起，连续点击从当前高度反向衔接，宽度与下沿固定；关闭Windows动画时直接开合。记录区通常增加260逻辑高度，长输入额外增加编辑空间，总高最多440并限制于可用屏幕。全文保留，浏览旧记录时新消息不抢滚动位置；开始输入后旧提示让位。高度过渡源码为`MainWindow.ChatMotion.cs`，布局调用在`MainWindow.MessageExpansion.cs`；原生窗口一次分配最大尺寸，实际显示高度读取`PresentedHeight`或`DesktopLayer.VisibleBounds`，每帧只通过`Reveal`改变区域。最新预览、原生检查及复现命令见 [重绘与可见性验证](docs/chat-redraw-visibility-verification.md)，聊天功能见 [聊天记录验证](docs/chat-history-verification.md)。

左侧标志由浅色六边形中心和三个外侧三角角块组成，以深色空隙分隔。AI 理解和执行时，六边形中心位置固定、只缩放不旋转，外侧角块各自缩放并围绕中心旋转：180 毫秒起转后，每 2.4 秒一圈同步缩到 72% 再恢复，收缩时空隙扩大并加速，展开时减速；结束后用 240 毫秒恢复原大小和平滑回位。思考动画优先于长句提示，思考期间仍可点击查看记录与长输入。提交/取消恢复单行输入并保留记录开合状态，关闭或退出清理全部动画；关闭 Windows 动画时提示用淡化表示，展开保持可用。输入一句需求，按 Enter 发送。比如：

- 让歌词变成两份，在边上加一只小猫，打开 Bilibili。
- 只把第二份歌词放大到 28 号，把小猫放到第一份下方。
- 把第一份歌词移到右上角，再改成蓝色。
- 移除小猫。 / 把所有歌词移到右边。
- 撤销刚才的修改。 / 退出Aurora。
- 导入 C:\Music\song.lrc。（换成你自己的完整文件路径。）
- 整理桌面图标，清爽一点。 / 图标排在左侧。
- 图标间距再紧凑一些。 / 改成宽松的排列。
- 恢复原来的图标排列。
- 换成清爽 Rainmeter 风格。
- 使用清爽 Mac 模板。 / 换成深色 Mac。 / 使用专注办公模板。
- 把时钟放到左上角，字号改成 50，底栏只留 VS Code 和 B 站。
- 保存为我的清晨桌面。 / 使用清晨桌面模板。

每份组件是桌面容器内的独立原生子窗口，没有任务栏应用窗口。对话标志可点击展开/收起聊天记录与长输入，底栏图标支持单击和拖动；位置、字号、颜色、移除与撤销通过 AI 对话执行，没有额外功能按钮、滑块、下拉选择、关闭按钮或手动移动入口。对话面板固定在主屏幕右下方，按 Win+D 即可看到。AI 正在处理时，输入「取消」「停止」或「算了」会立即取消本次请求。输入「退出Aurora」关闭本程序及其组件。

网页和软件启动无法通过组件撤销关闭。网页回执表示 Windows 接受了默认浏览器打开请求，不代表网页已经加载成功。网易云除常用路径外，还自动查询32/64位安装记录、开始菜单及桌面快捷方式；找不到时报告实际检查范围。其他软件保留原注册路径与常用位置查找。

Aurora 沿用原有 ClearDesk 本机数据目录、内部命名空间、窗口容器身份和单实例互斥量，已有配置与旧实例保持兼容。桌面配置保存在 `%LOCALAPPDATA%/ClearDesk/desktop.json`，账号连接独立保存在`gateway.json`。新建文件的默认持久工作区为`agent-workspace/`。请求通过Aurora网关使用关联账号的额度；本机工具在请求结束或取消后清理独立进程和控件身份，已经完成的系统操作可能保留。供应商密钥仅在服务器，登录密码不持久保存，程序不读取Codex凭据。

## 已安装网易云自动发现

“你在我的电脑上查找网易云，然后自己接入”交给既有`open_app cloudmusic`执行器，不要求重复授权或提供路径。该动作自动发现已有安装并发送启动请求，不修改Aurora程序或组件配置。未安装时明确报告找不到；安装后或为已有可执行文件创建开始菜单/桌面快捷方式后可重试。权限并不等于软件已安装，也不包含自动下载或安装软件。

定位与启动统一归`src/ClearDesk.Desktop/AppCatalog.cs`；`CloudMusicInstallation.cs`只读安装元数据和快捷方式，要求存在的本机绝对`cloudmusic.exe`。`CodexPlanner.cs`说明这类请求属于软件发现；`WindowsActions.cs`与`DockIcons.cs`复用同一个目录。独立发布位于`artifacts/app-discovery-app/`，正式入口仍为`启动Aurora.cmd`。真实查找、旧拒绝上下文下的真实AI、回归及解耦结果见[软件发现验证](docs/app-discovery-verification.md)。

```powershell
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --app-discovery <独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --app-discovery-native <独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj --artifacts-path <独立构建目录> -- --app-request <独立测试目录>
```

第一项临时创建唯一HKCU卸载记录及开始菜单快捷方式验证非默认安装路径，finally移除，不启动fixture。第二项只读真实本机安装，保存native-installation.json，不启动软件。第三项使用真实Codex，将旧失败/拒绝加入独立上下文后验证原句返回open_app计划；不分派执行，不写正式聊天或组件配置。

## 对话上下文与桌面图标显示

Aurora会将已保存的近期对话和实际执行结果带入下一条AI请求。因此可以连续说“隐藏桌面图标”“没有隐藏啊，右上角那些”“再显示出来”“隐藏”，后续省略目标时沿用前面明确的对象，重启后也能接上文。规划器最多保留12轮、32768字符，较早长内容会缩短；聊天全文另行保存，不按12轮删减。失败/取消也会进入语义上下文，未执行计划不会被标记为完成。

本机文件为 `%LOCALAPPDATA%/ClearDesk/chat-history.json`（聊天全文）和 `planner-context.json`（近期语义上下文与执行状态）。消息、计划及实际结果变更即写入，关闭不会删除；文件使用版本1、同目录临时写入/flush/原子替换和上次 `.bak` 备份。文件损坏时保留 `.unreadable-<随机ID>` 并验证备份，无法恢复或保存会在入口提示。上次运行被中断的待处理请求恢复为“执行结果未确认”，不会自动重做。完整聊天文件上限64MiB、上下文文件256KiB，超过时明确报告保存失败，保留此前文件；不默默丢弃旧聊天。既往已关闭且从未存盘的记录无法凭空恢复，自动保存从此版本的消息开始。

源码：`ConversationFile.cs`、`ChatHistoryStore.cs`、`PlannerConversation.cs`及`MainWindow.ChatHistory.cs`/`App.xaml.cs`注入。独立发布`artifacts/persistent-conversation-app/`；正式入口仍为`启动Aurora.cmd`。重启、故障、真实AI和解耦证据见[持久对话验证](docs/persistent-conversation-verification.md)。

```powershell
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --persistence <独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --restart-real-write <同一独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --restart-real-read <同一独立测试目录>
```

后两项必须依次在不同进程运行：第一项用真实AI隐藏图标并保存聊天；第二项重启恢复，再以“再显示出来”验证上文。两项均在finally恢复各自操作前的可见性，不写正式聊天/组件配置。

“隐藏桌面图标”/“显示桌面图标”使用 `set_icons_visible`，由 Windows 图标适配器改变实际 Shell 视图的 `FWF_NOICONS` 标志并读回验证；重复隐藏不会反向显示。操作不移动或删除桌面文件、不改图标排列备份、不进入组件撤销栈，也不隐藏 Aurora 自身组件/底栏。取消或验证失败尝试恢复原可见性，恢复失败会明确提示。

源码：`PlannerConversation.cs`、`GatewayPlanner.cs`、`MainWindow.xaml.cs` 的结果反馈，及 `DesktopIconService.cs` / `ShellDesktopIcons.cs` / `WindowsActions.cs` 的图标动作。历史证据见 [对话与图标修复验证](docs/context-icons-verification.md)，当前正式入口是 `启动Aurora.cmd`。

```powershell
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- <独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --native <独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj --artifacts-path <独立构建目录> -- --real <独立测试目录>
```

默认模式只使用替换CLI/Shell；`--native`实际隐藏/显示并恢复原可见性；`--real`用真实AI、MainWindow、Controller和WindowsActions执行上述四句，成功后按本任务授权保留图标隐藏，失败时恢复原可见性。测试数据/窗口独立，不写正式组件配置，不启动其他软件。

## Aurora工具与操作确认

当前客户端使用 `GatewayPlanner → INativeLocalToolRuntime → Aurora.Tools.NativeToolRuntime`。13个具名工具覆盖文件列表/搜索/读取/创建/唯一替换、PowerShell、公共网页读取/浏览器打开、窗口列表/UI Automation读取/控件调用/控件输入、窗口截图。模型提供JSON参数，本机验证后执行，无第二个模型代执行。工作区固定为 `%LOCALAPPDATA%/ClearDesk/agent-workspace`。

工作区内文件操作直接执行；工作区外读写/搜索、Shell、网页和桌面操作显示原始请求与具体目标/完整内容，点「允许一次」才执行。关闭、Esc或「拒绝」均拒绝；请求取消关闭确认窗口。终端是普通Windows用户权限，**不是操作系统沙箱**，不会自动提权或使用Codex自动审核。终端超时/取消关闭Windows Job，桌面UIA在Aurora独立工具进程执行，20秒超时或取消会终止该进程。每请求结束清理控件身份，已完成的外部操作可能保留。

组件、底栏和模板仍由Controller完整预检；组件撤销不回滚文件或系统操作。工具失败后禁止后续工具/组件修改，不能用模型的成功回复覆盖实际失败。截图只保存在本机，当前文字模型不能读图；网页工具是读取公共页面，并非搜索引擎。浏览器/软件仅能操作开放UI Automation的控件，不声称具有任意鼠标键盘、图像生成或第三方账户插件能力。实际目录与限制见 [原生工具验证](docs/native-tools-verification.md)。

入口为 `src/Aurora.Tools/`、Protocol的 `NativeToolCatalog.cs`、桌面的 `IsolatedDesktopTools.cs` / `NativeDesktopTools.cs` / `ToolApprovalWindow.xaml(.cs)`，由App组合。`--native-tools-smoke <独立目录>`验证真实自有窗口和确认UI，工具检查为 `tests/Aurora.ToolChecks`，网关检查为 `tests/ClearDesk.GatewayChecks`。旧Codex源码只链接到历史测试，正式程序集不编入；下面的AgentChecks命令仅供历史回归，不能作为当前产品工具验收。

```powershell
rtk proxy dotnet run --project tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj --artifacts-path <本任务独立构建目录> -- <本任务独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj --artifacts-path <本任务独立构建目录> -- --real <本任务独立测试目录>
rtk proxy dotnet run --project tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj --artifacts-path <本任务独立构建目录> -- --brightness <本任务独立测试目录>
```

`--real` 查询真实亮度并验证既有组件规划；`--brightness` 通过生产规划器实际改动 1 个百分点，在 finally 恢复原值并读回，证据写入测试目录 brightness-write.json。测试不启动额外 WPF 入口、不写正式组件配置，不证明所有硬件或其他系统任务都兼容。

## 一句话桌面模板

“换成清爽 Rainmeter 风格”调用 rain-calm，一起调整真实时钟/日期、歌词布局、软件底栏和桌面图标。当前四套模板：

| 名称 / ID | 布局 |
| --- | --- |
| Rainmeter 清爽 / rain-calm | 左上大时钟与日期、左下歌词、纯图标底栏、右侧舒展图标 |
| 清爽 Mac / mac-light | 左侧时钟与歌词、居中纯图标底栏、右侧正常图标 |
| 深色 Mac / mac-night | 右上深色时钟、左下深色歌词、纯图标底栏、右侧紧凑图标 |
| 专注办公 / focus | 左上时钟、右侧歌词，Codex/Word/VS Code 小底栏、左侧紧凑图标 |

内置模板替换当前组件布局为一份时钟、一份歌词、无小猫；没有歌曲时歌词照常自动收起。时钟使用本机实际时间和日期。可用一句话调整位置、字号、颜色及浅/深外观；时钟字号 12–56，歌词 12–38。底栏支持 32–64 图标大小和最多 12 个入口的名单/顺序，包含 Codex、B 站、Word、VS Code、网易云及主动拖入的桌面入口。窄屏按空间缩小显示，低于可读尺寸时拒绝新增，避开整理时已显示的Aurora窗口。底栏浅/深偏好保留在配置和模板中；按用户最新要求两种模式都不绘制背景框或名称。

底栏与组件均使用原来的原生桌面容器，Win+D 后保留。底栏只显示图标，可单击打开；应用响应完整矩形区域，图标内部透明处及四周留白也能点击、起拖和接收拖入，底栏外侧空白仍穿透。把桌面入口拖到底栏图标上固定，在栏内拖动调整顺序，拖到桌面空白处松手移除，Esc 取消拖动。原桌面文件保留，不移动或删除。AI 调整时暂拒绝拖动，避免覆盖正在执行的布局；单击打开仍可用。移除最后一个图标后底栏收起，说“显示底栏”恢复默认名单。失败简短显示在对话框内。

鼠标悬停时，仅当前应用图标在 160ms 内放大到 112% 并上移 3 个 WPF 逻辑像素，移开后 180ms 恢复；连续切换从当前大小自然衔接。命中矩形保持固定，图标不因放大抢占相邻应用。Windows 关闭界面动画时即时切换选中大小，仍可识别目标。拖动开始清除悬停，重新布局和关闭清理所有动画。使用方式及本机预览/验证范围见 [悬停动画验证](docs/dock-hover-verification.md)。

软件图标从本机安装取出；未找到入口时显示淡化的替代图标，单击给出实际原因，名称留给屏幕阅读器。“打开 B 站/打开 VS Code”等仍走软件/网页启动动作。B 站使用本地绘制的网页标记。Codex 支持本机 Microsoft Store 包的图标读取和按注册身份激活，未接入的软件不会伪装已安装。底栏不替换或隐藏 Windows 任务栏。

主动拖入的桌面快捷方式、文件和文件夹，以及此电脑/回收站/网络入口，登记在 `%LOCALAPPDATA%/ClearDesk/dock-entries.json`；仅接受当前用户或公共桌面的直接入口，不接受网络路径、嵌套文件和链接目录。原入口被移动或删除后，单击会提示重新拖入。AI 只收到这些已登记入口的 ID 和名称，路径留在本机；可以说“打开底栏里的某某”或调整其顺序。拖出后本地登记保留，以便个人模板再次调用。

“保存为清晨桌面”将当前所有组件（包括收起的歌词配置）、归一化位置、字号、颜色、外观、底栏和最后成功的图标方向/间距保存为个人模板。之后“使用清晨桌面模板”即可调用；重启保留，最多 20 套，同名个人模板更新，内置模板不覆盖。外观与个人模板位于 `%LOCALAPPDATA%/ClearDesk/look.json`，组件布局仍在 desktop.json，图标备份仍在 icon-layout-backup.json。

模板按 [Nexus](https://www.winstep.net/nexus.asp)、[Seelen UI](https://seelen.io/apps/seelen-ui)、[Rainmeter](https://docs.rainmeter.net/manual/getting-started/using-rainmeter/) 的布局原则重新实现，不是第三方皮肤的加载器。内置数据和来源保存在 `src/ClearDesk.Core/Templates/builtin.json`。AI 能按“清爽、深色、办公”等意图选择，也能组合已支持元素并保存新方案；当前不支持运行时搜索/下载皮肤、导入 .rmskin、生成壁纸或全新组件。模板不改变壁纸。

模板展开后先完整验证，再依次修改组件、底栏和图标。底栏/图标失败或取消时各自回滚；已成功的组件修改遵守原有部分完成语义，可说“撤销组件调整”。“恢复图标排列”只恢复图标。配置文件写入失败不会报告成功。

## 图标排列

“整理桌面/美化桌面”默认将主屏的 Windows 图标按名称排在右侧，保留均匀留白，避开当前Aurora入口和已显示的小组件。也可要求左侧、紧凑或舒展；只改间距时记住此前的方向，重启后仍能读取设置。每次整理先计算全部位置和保存原排列，空间不足时明确拒绝。

原排列及最近成功设置保存在 `%LOCALAPPDATA%/ClearDesk/icon-layout-backup.json`。“恢复图标排列”恢复上一次整理前的位置和相关排列标志；新增图标保持原位，已删除/改名的旧身份略过并计数。备份是单层的，新的成功整理会替换它；“撤销”仍针对Aurora组件，撤销图标请明确说“恢复图标排列”。中途失败或取消会尝试回滚本次位置，已有备份保留。

图标操作改变位置和定位所需的自动排列/对齐标志，不移动、删除、重命名文件，不更换图标或壁纸。首次支持主屏；显示器布局变动后暂不恢复旧坐标。当前不支持逐个图标细调、类别分区、图标大小、持续监控新增图标或多屏统一整理。AI 只收到白名单方向/间距摘要，图标名称、身份和坐标留在本机。

## 音乐与当前范围

没有歌曲时，歌词界面自动收起，位置、字号、颜色和份数仍会保存；检测到网易云系统媒体会话中的歌曲后恢复，暂停时保留显示。未检测到会话、歌曲标题为空、媒体关闭或暂时读取失败时收起。收起期间仍可通过对话细调配置；小猫和对话入口照常显示。

输入「导入」加本地 .lrc 文件的完整路径，AI 生成导入动作。执行器只读取本次原话中明确写出的本地绝对路径，拒绝网络路径和其他文件类型；最大 1 MB。无歌曲时导入也不会打开歌词卡片；检测到歌曲后按系统播放时间显示，缺少歌词时提示导入。换歌后清除前一首导入的歌词，避免显示错误内容。LRC 文件不会在重启后自动重载。

已实现：桌面嵌入、Win+D 保留、单个紧凑文字输入框、真实模型的结构化动作、主屏图标左右排列/间距/恢复、0–4 份独立歌词窗口及无曲收起、0–3 只小猫、0–1 份真实时钟/日期、位置/字号/颜色/浅深外观/移除、Mac 底栏、四套完整桌面模板、个人模板保存及调用、对话撤销、明确路径 LRC 导入、对话取消与退出、本地配置、Bilibili 等限定 HTTPS 网站和常用已安装软件启动。提供网易云系统媒体会话适配器及播放/暂停/上下首命令；本机测试时未检测到网易云会话，真实播放兼容性尚待验收。

待实现：网易云歌单和自动歌词获取、四象限真实软件布局与跨应用内容拖拽、通用新组件、伙伴自定义形象、任意 Rainmeter 皮肤导入、壁纸创作与搜索、语音输入、多显示器布局。当前组件按主屏幕可用区域保存和限制位置。桌面模式不支持全局置顶；旧配置的 Pinned 标志读入时归零。Explorer 桌面容器是 Windows shell 的实现细节，目前只在本机 Windows 11 验收；资源管理器重启后需重新打开程序，自动恢复与其他 Windows 版本待验收。

## Git 远端

远端 `origin` 的 fetch/push 地址均为 `https://github.com/NuxusAurora/Aurora_agent.git`；当前开发分支为 `codex/desktop-agent-v01`。

```powershell
rtk git remote -v
rtk git push -u origin codex/desktop-agent-v01
```

首次推送成功后，当前分支跟踪 `origin/codex/desktop-agent-v01`，后续使用 `rtk git push`。按项目约定只正常推送一次，失败即停止，用户明确要求重试后才再次推送；不自动拉取、变基或强推。已有未提交工作不随推送上传。

## 源码入口

| 路径 | 职责 |
| --- | --- |
| src/ClearDesk.Core/Contracts.cs、Actions.cs、DesktopController.cs | 动作、不可变组件记录、只读快照副本、完整计划预检、执行及撤销 |
| src/ClearDesk.Core/PlanSchema.cs、Lyrics.cs | JSON Schema 与 LRC 时间轴 |
| src/ClearDesk.Core/IconGrid.cs | 与平台无关的网格、边界及占用区域避让 |
| src/ClearDesk.Core/DesktopLooks.cs、Templates/builtin.json | 受约束模板/组件配置、布局展开、归一化捕获和纯 Dock 避让算法 |
| src/ClearDesk.Desktop/App.xaml.cs | 平台组合入口、单实例、全局生命周期 |
| src/ClearDesk.Desktop/MainWindow.xaml(.cs)、MainWindow.ProLayout.cs、WorkWindowProbe.cs、InputProbe.cs | 单个紧凑输入框、Pro 工具轨/项目栏/工作区/创建项目浮层、固定中心/独立角块的矢量标志、共享时钟同步周期局部缩放与变速、起转/恢复回位/清理、框内澄清/失败及实际 UI 状态验收；Pro 视觉与交互用 `--work-smoke <独立目录>` 生成截图和 `work-ui.json` |
| src/ClearDesk.Desktop/MainWindow.MessageExpansion.cs、MessageExpandProbe.cs | 全文与溢出测量、点击展开/收起、六边形提示和角块反转时钟、原生尺寸刷新回调及独立真实控件验收 |
| src/ClearDesk.Desktop/MainWindow.ChatHistory.cs | 当前会话只读消息记录、记录区开合/滚动与关闭清理；通过已有 message-smoke 验收 |
| src/ClearDesk.Desktop/DesktopLayer.cs 的 Reveal/VisibleBounds、MessageExpandProbe.cs | 聊天固定原生窗口及下沿圆角视口；message-smoke检查开合时窗口始终可见、原生大小不变、区域外排除及首帧输入固定，见 [重绘与可见性验证](docs/chat-redraw-visibility-verification.md) |
| src/ClearDesk.Desktop/MainWindow.AgentVariant.cs、AgentVariantPreferences.cs、AgentVariantProbe.cs | light/pro 图标选择、独立偏好、旋转与角块生长/收回时钟、快速反向/请求优先/关闭清理及 --variant-smoke 实际控件验收 |
| src/ClearDesk.Desktop/WidgetWindow.xaml(.cs)、WidgetHost.cs | 独立歌词/猫/时钟窗口、音乐显示订阅和时钟计时器清理 |
| src/ClearDesk.Desktop/DesktopLayer.cs、DesktopProbe.cs、NativeProbe.cs | 查找 Explorer；创建自己的原生容器承接现代桌面合成、WPF 挂载及 DPI/圆角；原生位置和生命周期验收 |
| src/Aurora.Tools/、src/ClearDesk.GatewayProtocol/NativeToolCatalog.cs | Aurora原生具名工具、严格参数、文件/终端/网页及审批/桌面适配契约 |
| src/ClearDesk.Desktop/IsolatedDesktopTools.cs、NativeDesktopTools.cs、ToolApprovalWindow.xaml(.cs)、NativeToolsProbe.cs | 独立Windows工具进程、UIA身份/截图、按次确认与真实自有窗口验收 |
| src/ClearDesk.Desktop/StateStore.cs、WindowsActions.cs、MusicSource.cs | 原子存储、限定网站/软件启动、网易云媒体适配 |
| src/ClearDesk.Desktop/MusicVisibilityProbe.cs | 明确启用的模拟音乐源；真实原生窗口的无曲收起、有曲恢复及清理验收 |
| src/ClearDesk.Desktop/ShellDesktopIcons.cs、DesktopIconService.cs | Shell 视图/图标身份、物理坐标、原子备份、恢复及失败回滚；每次操作释放 COM/PIDL |
| src/ClearDesk.Desktop/DesktopIconProbe.cs | 替换 Shell、真实桌面及真实 AI 图标验收；始终恢复原排列 |
| src/ClearDesk.Desktop/DesktopLookService.cs、DockHost.cs、DockIcons.cs、AppCatalog.cs | 独立外观配置/个人模板、Dock 生命周期、后台图标提取、限定安装与软件激活 |
| src/ClearDesk.Desktop/DockHoverMotion.cs | 底栏显示层缩放/上移动画、系统动画偏好与完成/销毁清理；由 DockWindow 的固定输入区域驱动 |
| src/ClearDesk.Desktop/DockEntries.cs、DockDropData.cs、DockInteractions.cs、DockInteractionProbe.cs | 显式桌面拖入登记、FileDrop/Shell PIDL 解析、点击/排序/移除意图、替换启动器及真实 AI 验收 |
| src/ClearDesk.Desktop/DesktopLookProbe.cs | 模板/存储/表面故障及取消、实际整套布局、真实 AI 与原图标恢复验收 |
| tests/ClearDesk.Checks/Program.cs | 核心边界与失败行为检查 |
| scripts/run.ps1、启动Aurora.cmd | 无构建产物时自动发布并启动 |

## 单文件 exe 发布

发布脚本为 `scripts/publish.ps1`，调用现有 `src/ClearDesk.Desktop/ClearDesk.Desktop.csproj`，使用 Release、win-x64、自包含和单文件发布；保留完整 WPF/反射能力，不裁剪程序集，原生运行库随 exe 内置并在首次启动时解压到系统临时目录。默认只输出 `artifacts/exe/Aurora.exe`，无配套 DLL、运行时配置文件或 PDB；已有的 `启动Aurora.cmd` 继续使用 `artifacts/app`。

在项目根目录运行，需要 .NET 10 SDK：

```powershell
rtk proxy powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/publish.ps1
```

`-OutputDirectory <目录>` 可指定交付目录；`-ArtifactsPath <本任务独立构建目录>` 可指定构建缓存。默认构建缓存为系统临时目录下唯一的 `codex-work/aurora-publish-<GUID>`，脚本结束清理；显式传入的缓存由调用者清理。脚本不启动应用或写入账号、聊天、组件配置。发布失败返回非零退出。

单文件运行验收使用同一个 exe 的 `--native-tools-smoke`、`--connection-smoke`、`--message-smoke`，每项指定独立输出目录；分别覆盖工具进程/确认、账号窗口和聊天/原生区域。后两项可从只含 exe 的目录启动，验收使用替换规划器/账号服务和独立数据，无真实模型请求。当前证据见[单文件发布验证](docs/exe-publish-verification.md)。

## 开发与验证

在根目录运行；修改前按 workbook 登记独立缓存及使用的输出位置。下面的 artifacts 位置是约定的本地输出，均不提交 Git。

```powershell
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path artifacts/build -o artifacts/app --nologo
rtk proxy dotnet run --project tests/ClearDesk.Checks/ClearDesk.Checks.csproj --artifacts-path artifacts/checks --nologo
```

真实原生验收会调用 AI、创建测试窗口并实际发送一次 Bilibili 打开请求。使用独立临时目录，测试配置不写入正式配置；测试结束自动退出，结果为 `smoke.json` 或 `error.txt`。

```powershell
$taskSmoke = Join-Path ([IO.Path]::GetTempPath()) ('cleardesk-smoke-' + [Guid]::NewGuid().ToString('N'))
$taskApp = Join-Path (Get-Location) 'artifacts/app/Aurora.exe'
$taskProcess = Start-Process -FilePath $taskApp -ArgumentList "--smoke-test `"$taskSmoke`"" -WindowStyle Normal -PassThru
$taskProcess.WaitForExit()
$taskProcess.ExitCode
Get-Content -LiteralPath (Join-Path $taskSmoke 'smoke.json') -Encoding UTF8
```

`main.png` 和各组件 PNG 是运行中实际 WPF 控件的渲染，不是完整桌面截图，也不包含原生容器圆角的裁剪结果。`NativeProbe.cs` 另查原生 HWND、Windows 可见样式与物理窗口矩形；探针也检查容器、alpha=255 重定向和 SoftwareOnly。样式、点命中和离屏渲染均不能独立证明桌面上的实际像素正确显示，需实际桌面观察。

将 `--smoke-test` 换为 `--capture-preview` 可只恢复对应测试目录 `data/desktop.json` 并生成外观预览，避免重复 AI 请求和网站启动。该模式输出 render.json，用 configured_widgets 和 rendered_widgets 分别记录已保存配置数和当前实际显示数；无歌曲时两者可以不同，不证明 AI 执行。

`--host-smoke <独立目录>` 不调用 AI、网页或模拟键盘。通过同一控制器创建两份歌词和小猫，移动第二份并读回真实屏幕位置，删除时确认原生容器已销毁，撤销重新创建，最后清空并确认资源释放；输出 host-smoke.json。测试时使用独立配置，正式实例需先退出，结束后重新打开正式实例。每个组件的层级为 Explorer → ClearDesk.DesktopHost → WPF；现代桌面仅给自己的容器加不透明 alpha 重定向，不修改 Explorer 样式。

`--smoke-test` 和 `--host-smoke` 的歌词显示检查需要网易云媒体会话中已有歌曲，否则明确失败。没有会话时使用 `--music-visibility-smoke <独立目录>`：只在该模式注入模拟音乐状态，核验真实窗口的无曲收起、有曲恢复、暂停保留、隐藏期间细调、布局副本隔离、已删除歌词不恢复、猫不受影响及退出清理，输出 music-visibility.json。它不调用 AI、音乐客户端或键盘，不证明网易云兼容性。正式实例使用真实 MusicSource，不使用模拟源。

`--desktop-smoke <独立目录>` 不调用 AI；创建自己的普通验收窗口，实际发送 Win+D，核验其最小化及桌面组件点命中，并只向本程序已获得原生焦点的输入框发送测试字符，然后再次 Win+D 恢复软件、关闭自己的验收窗口并恢复鼠标位置。输出 desktop-smoke.json。`--close-smoke <独立目录>` 验证请求途中关闭会先等待 AI 取消/清理，再关闭主入口，输出 close-smoke.json。

`--message-smoke <独立新目录>` 使用自己的互斥量、测试配置和替换规划器，允许正式实例继续运行，测试入口放在屏幕上半区。它触发真实标志控件的点击事件，检查空/短会话展开、成功/澄清/失败/取消记录、草稿保留、长记录滚动及旧阅读位置保持、长输入编辑、六边形提示、角块反转/连续点击、原生尺寸与固定下沿、思考优先及原有160帧动画回归；输出 message-expand.json、message-close.json 与 input/ 内的回执和预览。`--message-close-smoke <独立新目录>` 在六边形提示和角块反转同时运行时关闭，输出 active-close.json。两者均不调用真实 AI、不整理图标、不发送鼠标或Win+D；实际控件渲染不证明真实鼠标点击及桌面像素观感。证据和解耦复查见 [聊天记录验证](docs/chat-history-verification.md)。

`--variant-smoke <独立新目录>` 共用消息验收互斥量，必须与上述消息测试串行运行；使用独立配置及替换规划器，不调用真实AI。检查3/6角块、底部未裁切、草稿/记录保留、保存和重载、无效/保存失败、请求期间禁用、七个图形动画同步和取消；新增72个切换帧、先旋转再生长/反向收回、快速衔接、减少动画、开合聊天、请求打断及活动切换关闭。输出variant.json、variant-close.json及实际控件预览；最新运行命令及证据见 [切换动画验证](docs/variant-motion-verification.md)，后续DeepSeek接入条件见 [light/pro 验证](docs/agent-variant-verification.md)。

正式交付证据将保存在 `artifacts/evidence/`，结论与保留项集中记录于 `docs/verification-v01.md`。

图标验收模式均使用独立目录及配置，正式实例先退出，结束后重新打开：`--icons-probe <目录>` 只读真实图标视图；`--icons-service-smoke <目录>` 用替换 Shell 验证备份、重启后恢复、故障/取消及释放，不改真实图标；`--icons-smoke <目录>` 实际整理左右并完整恢复，读回位置及 Shell 标志；`--icons-ai-smoke <目录>` 先设左侧，再通过实际对话入口让真实 AI 改紧凑，确认方向保留，最后恢复最初排列。这些模式不发送键盘，不移动文件。详情及本机适配边界见 [图标整理验证](docs/desktop-icons-verification.md)。

模板验收同样先退出正式实例，传入独立目录：`--look-smoke <目录>` 验证四套完整布局、真实底栏/时钟容器、配置持久化与删除/撤销资源释放；`--look-ai-smoke <目录>` 通过真实 AI 设置深色模板、细调底栏、保存并调用个人模板；`--rain-ai-smoke <目录>` 验证一句话应用 Rainmeter 清爽、时钟字号 50 并保存。三种模式都会实际整理图标，finally 中恢复原位置/标志；输出 look-smoke.json、look-ai-smoke.json 或 rain-ai-smoke.json，并附 look-service-smoke.json 的替换表面/存储/Shell 故障及取消检查。`--input-smoke <目录>` 仅注入替换规划器，检查空闲/成功无字、框内澄清/错误、输入让位和取消；不调用 AI 或整理图标，输出 input-smoke.json 和实际控件预览。当前证据见 [模板与入口验证](docs/mac-templates-verification.md)。

`--dock-interaction-smoke <独立新目录>` 创建真实透明底栏容器，用录制启动器验证实际按钮事件、FileDrop 与原生 Shell 身份解析、排序/移除/取消契约、持久化、原文件保留、容量失败回滚、未知 ID/路径及整个计划预检；调用真实 AI 按名称打开已固定的验收入口，输出 dock-interaction.json。仅在该模式把测试目录 fixtures 视作桌面，不启动实际软件或改动用户桌面文件。它调用生产拖动接收/结束逻辑，不模拟鼠标。`--input-smoke` 现另检查持续旋转及所有结束路径的停转；`--close-smoke` 检查关闭前动画清理。用户已实际 Win+D 后确认新版标志、底栏显示和点击/拖入拖出「都正常」；最新证据见 [底栏与标志验证](docs/dock-interaction-verification.md)。

`--dock-hit-smoke <独立新目录>` 由 `DockHitProbe.cs` 使用独立配置/单实例、录制启动器和屏幕上半区底栏，允许正式实例继续运行。临时 Win+D 后检查 32/48/64 大小的 81 个原生命中点、9 次真实鼠标点击和 3 次 OLE 排序，核验外侧穿透、生产取消/移除契约及两容器释放；finally 恢复软件与鼠标。输出 dock-hit.json、透明控件预览和实际桌面底栏裁剪，不调用 AI 或实际软件。实现入口为 DockHost.cs 的成对显示/输入窗口、DesktopLayer.cs 的底栏可选 alpha/鼠标穿透参数；本机证据及限制见 [矩形命中验证](docs/dock-hit-verification.md)。

后续标志按参考图改为固定中心、独立角块，原先匀速版本及用户回执见 [角块动画验证](docs/mark-motion-verification.md)。当前加入周期缩放与变速，动画入口仍为 MainWindow。`--input-smoke` 采样 160 个实际渲染帧和实际经过时间，检查中心位置/方向固定、四个图形同步局部缩放、轨道不缩小、至少两轮缩放、空隙扩大、收缩时快于展开时、结束不跳角/大小、恢复与再发送，并输出 quit-motion.json 验证退出清理。`--close-smoke` 检查真实 AI 取消和所有旋转/缩放时钟清理。当前证据和动态预览见 [周期动画验证](docs/mark-breath-verification.md)；历史用户回执不代表此轮桌面像素验收。

AI 接入采用 [Codex 官方非交互模式](https://learn.chatgpt.com/docs/non-interactive-mode) 的结构化输出；WPF 逐像素透明已关闭，圆角使用原生区域，现代桌面容器采用 [SetLayeredWindowAttributes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setlayeredwindowattributes)。仅底栏容器使用颜色键移除背景，主输入框与其他组件保留不透明合成；[透明区域的命中行为](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#layered-windows) 由 Windows 管理。桌面子窗口挂载遵守 [SetParent 的样式与 DPI 约束](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent)。

## 一键批准

服务器已发布一键批准1.0.6；本机保持1.0.5，手动更多功能→更新→安装并重启后，在更多功能开启一键批准。仅本次运行，普通操作告知风险并自动批准，重大破坏或无法排除重大风险的命令仍单次确认。源码、发布回执/本机保持证据及复验集中见[一键批准验证](docs/one-click-approval-verification.md)。


## 空间唯一账号（2026-10-15）

当前账号、密码、角色、内测数据重置及专项验证入口统一见[空间唯一账号](docs/unified-space-accounts.md)。账号入口不再执行旧Aurora绑定。
