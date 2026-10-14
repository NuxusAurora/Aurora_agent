# Windows全功能正式发布（2026-10-13）

用户要求现用客户端和生产服务加入所有新功能。本次以已完成源码 `6059aa67ecc402c670429f36daf3cdcbe794cc0b` 的独立 Git 归档构建并部署；产品源码没有临时拼接候选，Mac与封存恢复内核未修改。另修复两处验收项目问题，见下文。

## 当前运行与范围

- 现用完整客户端：`artifacts/app/Aurora.exe`，Windows x64自包含；单文件：`artifacts/exe/Aurora.exe`。逐文件摘要与候选一致，完整客户端PID18200已独立启动并跨命令确认存活，可见窗口挂载 `ClearDesk.DesktopHost → Progman`。
- 生产发布：`/opt/aurora-gateway/releases/aurora-gateway-upload-all-features-20261013-6059aa6`，`current`已指向该目录；服务active，health为ok、provider_configured=true，只监听127.0.0.1:5284。现有SSH隧道已恢复，80/443入口保持。
- 全部已有功能一并进入本次完整包：自编组件与壁纸、原生工具、持续任务/独立浏览器/截图操作、账号与API key双登录及个人用量图表、任务栏同步避让；同时加入此前未进入正式版的完整对话与独立长期记忆、新对话归档、按目标选择恢复、克制问候与聊天文字选择、启动展开与欢迎、桌面/网页打字自然停正、登录标题栏与品牌图标。
- 候选和脱敏证据：`artifacts/all-features-20261013-6059aa6/`。`evidence/source.zip`、`source.json`、`product-source-hashes.json`与`package-manifest.json`对应实际输入和成品。此前各专项文档的「未部署」是当时状态；当前部署以本文为准。

## 实际验证

| 检查 | 结果 |
|---|---|
| Windows完整包、自包含单文件、Linux x64网关 | 三种完整发布成功，封存校验正常 |
| Core / 原生工具 / 网关组合 | 137 / 55 / 369项通过；网关使用替换供应商 |
| 恢复与账号 / 记忆及持续任务 / 个人控制台 | 106 / 55 / 36项通过 |
| 修复 / 完整持久化 / 跨进程检查点 | 15 / 8项及写入→独立进程读取通过 |
| 网页图表、来源、自然停正 | Node共29个子测试通过 |
| 两种成品的实际WPF及WebView2 | 各完成启动、打字、登录、可选恢复、聊天、活动关闭、档位、任务栏、浏览器/截图交互和原生工具十组检查；退出及JSON回执均通过 |
| 生产供应商模型规格 | 实际 `/models` 返回Flash上下文1048576、输出393216；仅记录规格，不输出供应商密钥 |
| 真实生产记忆流程 | 用户原话偏好提取→本机保存→新对话归档→另一个进程读取/询问→更正→明确遗忘全部通过；代码不进入长期记忆，问候无主动建议 |
| 原凭据与恢复门禁 | 原DPAPI凭据仍能在线认证；临时账号正确密码通过、错误密码拒绝，无门禁放宽 |
| 生产用量与清理 | 六次真实模型采样累计22333 Token、预留0；临时账号停用，临时额度撤销，实际结算记录保留 |
| 数据与发布一致性 | 服务切换时全部既有数据摘要保持；服务器四类数据文件0600。客户端部署时14个既有文件保持，启动后13个非运行锁文件仍保持；新增欢迎标记为正常启动行为 |

真实查看了WPF启动/欢迎、200%登录窗及可选恢复清单预览，生产登录网页也已在真实浏览器查看。系统字体、清楚字段层级、紧凑输入条、必要空/禁用/错误状态与简短文案保持；按ios-hig-design/widgetkit的适用原则及avoid-ai-design的app-component/detect范围复查。未用编译结果代替视觉验收；本轮没有扩大为全平台可访问性、多屏或任意第三方网站验收。

首次工具取消检查在3秒截止前尚未创建子进程，独立诊断测得PowerShell冷启动3.37秒；验收改为等待真实子进程就绪后取消，仍保留20秒就绪等待和30秒总截止，并验证后代被Job终止。恢复检查项目复用AccountChecks后漏引用ModelMetadataFixture，补齐测试文件引用；恢复内核及产品逻辑不改。旧修复检查必须通过它自己的exe运行，使用dotnet入口会导致历史CLI替身无法启动，改用既有正确入口后15项通过。

单文件版首次视觉输入读回与预期Unicode文字不符，保留截图/失败记录；同一成品在新的独立目录完成全部35项交互。具体触发原因未确定，没有改变输入实现或以失败回执报告成功，不能据一次重跑推断所有输入环境均稳定。

## 使用、数据与回退

正式入口仍为`启动Aurora.cmd`，或直接运行完整包/单文件。个人网页`http://127.0.0.1:5284/client/`，管理网页`/admin/`；网站内存会话在服务重启后需重新登录，桌面持久凭据已验证有效。

「开始新对话」在本机归档活动对话；「记住以后……」、稳定偏好、更正和明确遗忘走独立记忆库。数据仍在`%LOCALAPPDATA%/ClearDesk`的`gateway-context/`、`memory/`与`tasks/`，详见[记忆库](memory-library-verification.md)。原来已经被旧版本淘汰的历史无法恢复。恢复窗口可勾选目标，两个恢复操作均需当前账号密码，详见[恢复验证](recovery-verification.md)。

服务端受保护备份：`/var/backups/aurora-gateway/aurora-gateway-upload-all-features-20261013-6059aa6`；回退包为`/opt/aurora-gateway/releases/aurora-gateway-upload-unified-20261013-ee8586f`。上线后已有真实采样结算，不得直接用部署前账本覆盖现在的账本。

旧客户端包在`artifacts/backups/all-features-20261013-6059aa6/`。本机两份数据备份在`%LOCALAPPDATA%/AuroraDeploymentBackups/all-features-20261013-6059aa6`及同名`-complete`目录；后者包含整个原数据根，仅当前用户与SYSTEM可访问，不能提交Git。未重置密码、额度或用户历史。

复验采用新的独立缓存：构建对应`tests/*.csproj`后运行测试exe；`ClearDesk.RepairChecks.exe --persistence <目录>`验证完整历史；两种成品可用`--startup-smoke`、`--typing-smoke`、`--connection-smoke`、`--recovery-smoke`、`--message-smoke`、`--message-close-smoke`、`--variant-smoke`、`--taskbar-smoke`、`--agent-interaction-smoke`、`--native-tools-smoke`各加独立目录。部署继续使用`scripts/deploy-client.ps1`和`scripts/server/deploy-release.sh`，必须完整包与配套网关一起更新。

## 解耦复查

通过，范围为本次发布组合、部署入口及两处验收修复。核对实际App注入/退出释放、GatewayPlanner→PlannerConversation/UserMemoryStore→Protocol→Engine/ProviderModels，以及部署脚本的包/备份/进程/服务生命周期。模型只建议记忆候选，客户端验证与保存；Engine不读本机记忆文件，部署工具不参与业务认证；恢复密码及封存保证保持。测试修复只改变验收就绪时序和显式fixture引用，没有增加产品依赖。功能测试与结构结论分别记录；既有平台适配依赖保留，不扩展为历史架构重构。
