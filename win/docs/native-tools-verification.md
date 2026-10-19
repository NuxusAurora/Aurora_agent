# Aurora 原生工具验证 · 2026-10-12

已按用户要求将正式客户端工具迁移为Aurora自己的执行器。正式程序集排除CodexPlanner/CodexLocalTools，App没有CLI回退；旧文件仅链接到历史测试，不修改用户的Codex安装、登录或全局配置。模型仍通过已有Aurora网关提供，工具执行无需第二个模型。前置责任契约见 [计划](plans/aurora-native-tools.md)，日常入口见 [RUNBOOK](../RUNBOOK.md#aurora工具与操作确认)。

## 工具与行为

| 工具 | 当前能力 |
|---|---|
| list_files / search_files / read_file | 本地列表、字面文本搜索、带行号UTF-8读取；目录链接不跟随，列表/搜索最多200项、扫描2000项及5层 |
| write_file / edit_file | 明确覆盖布尔值、唯一字面替换、同目录flush/原子提交、写后读回；文本文件至多1MiB |
| run_shell | 普通Windows用户PowerShell，无自动提权；按次确认完整原文/目录；默认60秒、至多120秒，返回实际退出/stdout/stderr，Windows Job清理后代 |
| fetch_url / open_url | 公共HTTP/HTTPS有界页面文本与默认浏览器打开；fetch无Cookie/代理/凭据/重定向，连接时重验DNS并固定当前公共IP；不是搜索引擎 |
| list_windows / inspect_window | 可见窗口身份和有界UIA树；最多100个控件，密码值不返回；控件身份120秒内、一次性使用 |
| invoke_control / set_control_value | 仅操作真实观测到且仍属于原窗口/进程的Invoke/Value控件；不猜坐标、不替换目标；输入读回，Invoke后仍须另读效果 |
| capture_window | 读取窗口所在屏幕区域的实际像素为工作区PNG；窗口被遮挡时可能包含遮挡物；不声称当前文字模型能看见截图 |

工作区为 `%LOCALAPPDATA%/ClearDesk/agent-workspace`。工作区外文件读写/搜索、终端、网页、窗口/UIA与截图显示原始用户请求、具名操作及完整参数，按「允许一次」执行；拒绝/关闭/Esc不执行。确认取消关闭窗口并清空内容。程序/配置/凭据及已识别源码目录的直接文件访问被拒绝，递归扫描也不能从父目录进入这些范围。Shell并非OS沙箱，可以影响用户账户可访问的工作区外资源，因此必须审阅原文，不能把本次改动称为继承Codex自动审核。

桌面适配器通过仅含具名JSON参数/结果的管道启动Aurora自己的隐藏UIA工作进程，无CLI、插件或浏览器扩展。浏览器URL启动归主应用的启动适配器，不放入请求结束会销毁的UIA进程树。第三方UIA卡住时，20秒超时/取消杀掉该进程；每请求结束销毁进程及控件身份。终端后代也在作业完成时清理，不用于启动需要持续运行的后台程序。失败返回实测错误，后续工具和组件动作停止，模型的成功回复也不能覆盖失败。已发起的外部操作可能保留，组件撤销不回滚它们。

## 实际验证

- `Aurora.ToolChecks`：35项，通过真实UTF-8创建/唯一替换/读回、覆盖保留、参数错误、链接隔离、按次拒绝及原话/目标、默认拒绝、中文PowerShell/失败/有界输出、真实超时和后代进程清理。HTTP解析/公共地址限制使用替换HTTP内容，未将其称为真实网页兼容验收。
- `ClearDesk.GatewayChecks`：109项，含25项原生回路/目录/严格参数/能力匹配/拒绝后的假成功保护，加原有网关、账本及管理网站回归。真实本机HTTP服务+替换供应商决策调用实际文件工具，三轮返回真实读回结果并分别结算；没有调用真实DeepSeek。
- 完整Release候选的 `--native-tools-smoke`：27项，真实独立WPF窗口列举/UIA读取/中文填写/按钮调用及文件效果、实际屏幕截图、一次性/请求结束身份清理、模拟卡住的实际工作进程超时/取消终止、确认显示/允许/拒绝/关闭/取消、开发源码根保护及程序集不含两种Codex运行时类型。
- 原有Core 88项、Repair 15项、令牌窗口28项通过；聊天记录/原生可见区域及light/pro动画验收正常退出，保留160帧等原有检查。未运行真实Codex模型。桌面Release发布无编译警告或错误。
- 已查看实际WPF确认预览及自有窗口屏幕截图。确认UI采用原有系统字体、克制深色层级、左对齐和可滚动原文，命令使用等宽字体；默认焦点为拒绝，没有Enter默认授权。按现有app-component设计系统复查，无通用营销卡片/渐变/装饰动效；布局适配当前200% DPI工作区。控件渲染预览不代表完整Explorer桌面动效验收。

证据集中在 `artifacts/evidence/native-tools/`：tools/gateway/desktop/connection/message/variant.json、native-visibility.json、approval.png、fixture-screen.png及部署回执。生成证据与发布包不提交Git。

## 发布与当前限制

正常WM_CLOSE关闭原正式PID41944，完整发布后源目录保护复查再次正常关闭候选10428；最终正式PID16756。`Aurora.dll`、`Aurora.Tools.dll`、Core/Protocol与deps等完整包与最终候选逐文件摘要一致，Explorer→DesktopHost→WPF正常挂载、可见，当前物理预分配720×880。现有desktop/look/dock/icon/chat/variant/planner/gateway配置与旧令牌文件的原字节或缺省状态保持。独立发布保留在 `artifacts/native-tools-app/`，旧包保留在 `artifacts/backups/`。

服务器发布为 `aurora-gateway-upload-native-20261012-91c2`，沿用原回环5284和SSH隧道。服务active、health=ok，上传归档SHA256与本机一致；服务器网关/Protocol DLL与Linux候选一致，provider.json及tokens.json摘要未变。未修改80/443入口或已有管理员网站。

当前服务器 `provider_configured=false`，本机 `gateway.json` 仍缺省，未自动填写令牌或密钥。因此**真实模型驱动工具尚未验证，当前正式客户端需要配置网关后才能继续AI请求**。在管理网站安全输入DeepSeek Key，再使用客户端「令牌」入口连接，按 [网关手册](gateway-runbook.md#安全输入密钥验证启用) 验证。无Codex回退，这是本次明确要求的行为。

只支持开放UI Automation的Windows控件；任意鼠标/键盘操作、浏览器DOM协议、搜索引擎、视觉模型、图像/视频生成及第三方账户插件未接入。当前工具可以独立扩展目录和适配器，不把这些未来能力宣称为已完成。

## 解耦复查

### 2026-10-15 独立发布包探针修复

原生工具失败已复现于源码目录外的自包含EXE：UIA、截图、工作进程和审批检查完成后，`App.ToolProtectedRoots().Single()` 因开发目录集合为空抛出 `Sequence contains no elements`。该集合允许零个或多个根，不能作为验收夹具的唯一来源。

`NativeToolsProbe` 现在显式注入两个自建保护目录，保留发现的真实开发根；分别断言拒绝写入、无文件副作用、没有触发审批，并以工作区正常写入作为正向对照。生产保护根发现、ToolPaths及恢复模块不改动；失败额外保存已通过的检查列表。

复验入口（仓库根目录）：`rtk proxy powershell -NoProfile -File win/tests/NativeProbePackageChecks.ps1 -Executable <候选EXE> -OutputDirectory <全新隔离目录>`。脚本复制并核对同一EXE，以零个和两个开发根分别运行真实原生探针；所有目录标记与文件写入仅发生在测试夹具内。

候选验证继续暴露旧消息探针与当前窗口契约不符：假定Explorer父容器、使用会隐藏独立窗口的VisibleBounds、硬编码44高度和旧用户消息身份。`MessageExpandProbe` 现按实际顶层/嵌入关系选择HWND，以SurfaceViewportBounds查询显示区域，验证收起回到启动时紧凑高度，并保留父关系、尺寸、圆角、裁剪、重绘、动画和用户消息身份断言。App仅对message验收模式注入固定的空任务栏快照，避免真实Shell避让干扰动画几何；正常运行仍使用真实任务栏适配器，任务栏行为由专用taskbar探针覆盖。

串联的InputProbe也同步核对当前短活动状态与独立窗口契约，保留160帧旋转/缩放、成功/澄清/错误/取消和退出清理检查，不改变生产状态文案或动画。

复验：发布包在零个、两个开发根下均退出0，各29项；消息/裁剪和串联输入/160帧动画及退出清理已实际通过。三项基础验证与交付摘要在main最终提交生成的同一候选上再次执行，最终回执保存在 `artifacts/native-probe/evidence`。

解耦复查通过，范围为三个验收探针与App的测试依赖组合：探针拥有夹具及证据，依赖现有运行时/窗口查询契约；生产运行时不依赖探针，普通启动和恢复契约保持。App仅为显式message测试选择现有任务栏读取依赖，不更改普通运行组合。

**通过，范围为本次App/GatewayPlanner/Protocol目录/Engine → Aurora.Tools → 审批与Windows进程适配及直接调用方。** 主代理按requesting-code-review、decoupling-check复查最终diff、真实调用方、资源及取消/销毁路径；修复了失败后模型成功回复覆盖实测错误、UIA线程不可强制取消、开发源码目录未受保护以及浏览器启动可能归入可销毁工具进程树的问题，没有剩余的已确认阻断缺陷。

证据：Core未修改源码或新增项目引用，仍独立通过88项；工具类库仅引用Protocol且不含WPF/供应商/Controller；Protocol没有平台执行器。替换供应商及HTTP、审批委托、桌面适配器可独立注入。GatewayPlanner只持有请求级工具记录与语义历史，App注册并拥有运行时，WPF只返回按次确认决定；工具不可改组件状态。工作区生成文件持久保留，临时提交文件清理；Windows Job/工作进程、管道与确认取消分别归自己的生命周期。实际进程清理/请求作用域及既有UI回归验证支持这些边界，测试通过不单独作为解耦证明。

保留项：终端依赖Windows PowerShell/Job；桌面适配器依赖Windows UIA/GDI与Aurora可执行程序。历史Codex代码只供测试回溯；旧客户端协议仍可调用其已配置运行时，新客户端不接受该调用。既有组件受约束动作与WindowsActions保持，未扩大到历史架构重构。

## 重建与验收

在项目根目录运行，输出使用新的独立目录：

```powershell
rtk proxy dotnet run --project tests/Aurora.ToolChecks/Aurora.ToolChecks.csproj -c Release --artifacts-path <工具构建目录> -- <新的工具检查目录>
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <网关构建目录> -- <新的网关检查目录>
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <桌面构建目录> -o <桌面候选目录>
<桌面候选目录>/Aurora.exe --native-tools-smoke <新的桌面检查目录>
```

工具调用格式采用 [DeepSeek Tool Calls](https://api-docs.deepseek.com/guides/tool_calls/)，Windows控件采用 [Microsoft UI Automation InvokePattern](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.invokepattern.pattern?view=windowsdesktop-10.0)；源码和实测结果才是此版本能力依据。

## 终端成功摘要修复（2.0.23，2026-10-18）

`ToolOutcomeSummary.Describe` 不再为成功的 `run_shell` 返回通用完成提示，避免 `GatewayPlanner` 收集多次相同文案后由聊天层整批追加。正常执行和恢复已成功的任务步骤共用此规则；原始工具输出、执行次数、任务持久记录及失败优先分支保持。任务栏、壁纸等已有可验证结果摘要保留。

回归入口：`tests/Aurora.AgentLoopChecks/ToolSummaryChecks.cs`，通过现有 GatewayPlanner → ConversationSession 链测试十次成功命令、旧任务恢复且不重放、成功输出持久保留、失败详情进入最终聊天，以及普通失败/command_failed/denied/timeout 摘要和其他工具摘要。使用替换 HTTP/执行器，不调用收费模型或真实终端。旧 Protocol 程序集使十次成功命令的最终回复断言失败；修复后完整任务循环检查 208 项通过。

解耦复查通过，限 Protocol 摘要 → Planner 收集 → 会话拼接直接链：显示规则保持单一归属，不在两处聊天入口添加过滤或去重，不改变执行器、失败策略、任务状态/格式、取消或恢复生命周期，没有新增接口、共享状态或反向依赖。

客户端版本为 2.0.23。本机交付沿用 `scripts/publish.ps1` → `deliver-candidate.ps1` → `install-client-candidate.ps1`。main 检查、基线对照、单文件候选批准及正式安装的实际结果集中保存于 `artifacts/shell-summary/`，以对应 JSON 回执为准；服务器交付见下节。

## 2.0.23 服务器交付（2026-10-18）

用户授权发布后，复用已验证源码 `0cd0acc1ee6be6ac32802c564836efea0a5d178b` 的同一 2.0.23 单文件，服务器公开版本由 2.0.10 前进至 2.0.23；没有重新构建客户端。完整包 248976943 字节，SHA-256 `12c0747db36007652cb54f2c437e336658e2a4ea352dd881e8be1e7b47c0fbf6`。以服务器 2.0.10 实际摘要匹配的旧载荷生成 15842192 字节差分（6.36%），重建后 SHA-256 与完整包一致。

同一候选通过 `validate-update-candidate.ps1` 的基础客户端、59 项差分/回退、菜单及快捷更新检查；同一未修改 Inno 定义封装的标准 Setup 通过 40 项独立身份安装、升级、重装、卸载及模拟数据保留检查。正式 Setup 为 `Aurora-Setup-2.0.23-win-x64.exe`，299765023 字节，SHA-256 `40fe3a36125d377d4f69caf260c22341dfa18c0ab4d8599f86426a18c696a867`；编译器及 Microsoft 运行时均核对有效签名，临时编译器已正常卸载。

固定入口 `/usr/local/sbin/aurora-deploy-windows` 返回成功，完成包摘要、公开/回环版本清单、服务健康及差分范围响应核验；网关业务二进制、账号/额度数据及无关 Nginx 配置摘要保持。受保护回执位于 `/var/backups/aurora-updates/aurora-client-update-2-0-23-shell-summary-01a152c2`。既有保留策略验证后保留 2.0.10/2.0.23，删除 2.0.9。

官网既有 `/downloads/aurora/windows` 动态读取最新版本的 Setup 路径，因此另在同一服务器发布锁下核对并原子安装对应 Setup；门户源码保持、ready=200、匿名下载仍为401，无门户业务重启。发布完成依据两次部署的成功回执；实际生产账号下载及旧客户端安装仍由用户触发。本次发布未安装或重启本机客户端，已有三个程序基线与正式进程前后核对保持。

持久证据与包统一保存在 `artifacts/client-updates/2-0-23-shell-summary-01a152c2/`，关键回执为 `evidence/publication.json`、`release-receipt.log`、`installer-deploy.log`、`upload-cleanup.json` 及 `local-after.json`。本次两个上传副本均在确认无进程依赖后清理，正式发布文件摘要保持。解耦复查通过：仅既有打包/更新部署层消费同一载荷，官网按现有下载映射提供 Setup；未更改客户端更新契约、业务状态、Mac 或恢复内核。
