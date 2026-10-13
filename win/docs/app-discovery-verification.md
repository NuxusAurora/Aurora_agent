# 网易云发现与已授权请求 · 2026-10-12

用户反馈已授予权限，Aurora仍在“你在我的电脑上查找网易云，然后自己接入”后回复不能接入或扩展程序。正式本机没有gateway.json，仍使用Codex；既有调用已包含--approve-for-me和:workspace，并非自动审批拒绝。

## 原因和修改

原提示词将Aurora配置/源码的保护规则泛化到软件发现；AppCatalog只查默认App Paths及三个固定网易云目录，未查卸载记录、32位注册视图或快捷方式。现在明确将这类已授权请求交给既有open_app cloudmusic，由AppCatalog读取本机安装信息，不要求用户重复给路径或授权，也不把发现软件误说成改程序。

CloudMusicInstallation读取当前用户/本机的32/64位App Paths和匹配网易云的卸载记录，支持InstallLocation、带图标索引的DisplayIcon及UninstallString所在目录；仅从卸载字符串提取目录，不执行命令。缺失时读取用户/公共开始菜单及桌面快捷方式；跳过目录链接，不全盘扫描。候选必须是存在的本机绝对cloudmusic.exe，拒绝网络目标和其他程序名。原固定路径及其他软件的查找顺序保持兼容，失败报告已检查的范围。

## 验证

- 改前回归：自定义安装目录、带引号/索引图标、卸载器所在目录、开始菜单快捷方式4项失败；错误程序名拒绝通过。
- 改后5项全部通过。fixture仅用于定位，不启动假的exe；独立临时HKCU卸载键及唯一开始菜单快捷方式在finally清理。
- 真实GPT-6 Luna请求，预先保存旧安装失败和截图中的旧拒绝，再发送用户原句，返回单个open_app cloudmusic且reply为空，没有把未执行动作说成完成。证据为artifacts/evidence/app-discovery/app-request.json。
- 12项AgentChecks、15项RepairChecks及88项Core检查通过；CLI权限、组件整批预检、真实结果上下文、取消/超时和进程树清理保持。
- AgentChecks原来的路径比较在传入正斜杠目录时误报CLI优先级失败；验收入口统一Path.GetFullPath后12项通过，生产CLI选择逻辑未改变。
- 本机只读定位约965ms，未找到已安装的网易云；发布包只读查找约550ms，结果相同。独立C:/D:的cloudmusic.exe文件搜索也未发现；这说明本次检查没有安装证据，不能声称真实软件已接入或启动。正式用户文件、配置、注册表和快捷方式未被修改；不自动下载安装。native-installation.json保存真实结果。
- 发布程序集使用保留的正式Core/Protocol，重新执行5项安装发现和真实Luna原句均通过；仅在独立数据目录规划，不启动软件或更改正式聊天。证据位于package-native和package-real。

## 解耦复查：通过（本次调用链）

检查CodexPlanner→ActionPlan→Controller→WindowsActions→AppCatalog，以及DockIcons→AppCatalog。安装证据只留在Windows适配器；AI仍接收白名单app身份，不返回任意程序路径、Shell文本或新动作。Core无新增平台依赖，组件状态、撤销、聊天及规划上下文格式不变。

AppCatalog统一定位/启动；CloudMusicInstallation只读元数据，所有注册键和快捷方式COM对象用using/finally释放，不引入持久缓存或共享可变状态。没有改变审批参数、工具失败/取消或进程生命周期。仍保留原有源码和配置保护，已授权软件发现通过现有动作完成。真实软件启动及网易云媒体会话仍需安装存在后单独验证。本任务未改UI外观，不将构建当作视觉验收。

## 运行和产物

入口、验收命令和发布目录集中记录在RUNBOOK的“已安装网易云自动发现”。独立发布为artifacts/app-discovery-app；从已提交d9ea114快照仅覆盖本次3份生产源码，不包含管理员网站的进行中修改。初次publish成功后哈希脚本因本机PowerShell缺少Get-FileHash退出，改用.NET SHA256完成核对，不将该脚本失败误报为编译失败。重新编译的依赖字节与原正式包不同，因此将原正式Core/Protocol复制到候选并执行上述发布程序集验收，保留原deps.json。

正常关闭正式PID7296，原子替换Aurora.dll后重启30184，并同步匹配的Aurora.pdb；DLL SHA256为6FA46D27CA52AA3AA7CA1F0991FACF81D225442901B7A64FC52A2B48E418FF7D，与候选一致。正式Core、Protocol、deps原字节保留。已有look.json、chat-history.json、planner-context.json及agent-variant.txt重启前后字节一致。初次定位脚本受PowerShell读取无BOM脚本的字符编码影响，未找到窗口并在关闭/替换前退出；用Unicode转义匹配后正常关闭成功，没有强制终止。

runtime-update.json的GetWindowRect由DPI不感知PowerShell读取，记录为虚拟化360×440；后续只读DPI感知核对runtime-native.json确认192DPI、实际720×880、窗口可见、原生圆角区域804..868，与重绘基线相同。这是本机窗口/程序集验收，不作为完整桌面像素或动效质量证明。正式输出已释放；其他任务工作区改动均保留。
