# Aurora · Windows 桌面 Agent

<!-- aurora-server-release-workflow:start -->
- Windows 新版本默认仅发布自有服务器，本机保留旧版测「更多功能→更新」。独立构建和验收候选，不覆盖 artifacts/app、artifacts/exe 或现用 Aurora.exe，不运行 scripts/deploy-client.ps1、不替换或重启现用客户端。上传后读回清单/包并核对本机旧版保持；安装由用户手动点击，未经另行明确要求不代点。操作与验收集中见 docs/server-release-workflow.md；此条优先于历史直接更新本机正式包的发布流程。
<!-- aurora-server-release-workflow:end -->

<!-- aurora-desktop-organization:start -->
- 整桌整理先询问风格；明确风格后，默认风格壁纸、真实最近8个软件底栏、隐藏图标、习惯组件及任务栏自动隐藏，结束汇报实际结果，附加要求优先。近期软件入口可经本机完整目标确认登记，覆盖旧仅显式桌面拖入限制；路径不进模型、候选请求结束清理，底栏复用外观事务。详情、数据范围及验收限制见docs/desktop-organization-verification.md。
<!-- aurora-desktop-organization:end -->

<!-- aurora-memory-library:start -->
- 用户最新要求对话记忆不设轮数/字符上限，单次对话依当前模型规格。PlannerConversation/ChatHistoryStore保存完整内容；「开始新对话」先原子归档活动对话，长期记忆保留。UserMemoryStore独立拥有memory/user-memory.json，只接受当前用户原话的长期指令/喜好及明确更正/遗忘，拒绝代码/工具输出/凭据，存储失败不发布。Protocol只给有类型候选，Engine只给建议，不能写客户端文件。模型窗口/输出从供应商/models读取，取消人工文字、历史轮数、工具窗口和固定输出Token限制；账本额度、工具参数/身份/审批与操作超时仍保持。此条优先于旧上下文上限与64轮滚动说明；运行、证据与候选部署限制见docs/memory-library-verification.md。
<!-- aurora-memory-library:end -->

<!-- aurora-api-key-login:start -->
- 用户最新要求开放个人API key与双登录入口：右上角及右键为「登录」，先选账号或key；账号继续浏览器单次授权直接用关联额度，API Key分组中的账号请求显示「登录使用」。key在桌面校验后直接使用、不需要账号登录；创建/撤销归ApiKeyStore与个人Cookie/Origin/CSRF，不增加额度。GatewayCredentials只组合可信LedgerAccess，Engine/工具不读key或网站状态；DPAPI候选/原子保存/后发布及封存的恢复账号密码保证不变。当前候选、存储与验收见docs/api-key-login-verification.md；本条优先于旧的点击账号即自动开网页登录约定。
<!-- aurora-api-key-login:end -->

恢复内核 `src/Aurora.Recovery/` 已按用户要求封存。未经用户明确授权修改恢复内核，不得改源码、项目、Frozen.targets、内核 AGENTS.md 或绕过摘要校验。恢复必须验证当前客户端账号密码；不能改成专用密码、离线密码、旧维护令牌或 UI 标志放行。安全相关适配器 `WindowsRecoverySupport.cs`、`RecoveryPasswordProtocol.cs` 以及 AccountStore 的密码复验契约同样不得降低这些保证。运行时备份与日志不开放给 Aurora 文件工具；保留任意终端能力的同用户权限限制见 docs/recovery-verification.md。

Windows 自用应用，清爽 Mac 风格。用户要求真实 AI 理解并操作桌面，同时保留细调入口。主代理开发，不使用子代理。开始对应任务前读取下表技能，用户的新要求优先。

## 默认开发范围

本项目默认开发 Windows 分支（`win/`）。除非用户明确要求处理 Mac，否则需求分析、实现、测试、构建和交付均以 Windows 为范围，不考虑 Mac 适配，不修改 `mac/`。两平台继续保持独立。

## 项目技能

2026-10-12 按新项目规则扫描了本会话完整技能目录、实际 C:/Users/jacky/.codex/skills（含 .system）、C:/Users/jacky/.agents/skills、项目技能目录及本会话各已启用插件的精确版本技能目录。项目内技能目录不存在。额外本地技能 review-agent、teach 已纳入候选，没有当前用途。未扫描其他插件缓存历史版本或整个磁盘。

采用 .NET 10 / WPF 原生 Windows 窗口；Apple 相关技能只采用界面原则，不引入 Apple API、Xcode 或 Swift 技术栈。ChatGPT Pets 面向另一个产品，不适用于本程序的小猫。

| 技能 | 触发条件 | 项目用途 | 有效路径 |
| --- | --- | --- | --- |
| brainstorming | 需求、产品或交互仍有实质歧义 | 初步讨论已执行；后续范围变化时使用 | C:/Users/jacky/.codex/skills/brainstorming/SKILL.md |
| project-workbook | 修改项目或共享产物前 | 登记范围及独立临时产物，结束清理 | C:/Users/jacky/.codex/skills/project-workbook/SKILL.md |
| decoupling-check | 功能、修复、代码计划 | 前置责任契约和后置实际调用链审查 | C:/Users/jacky/.codex/skills/decoupling-check/SKILL.md |
| writing-plans | 跨模块实施或复杂依赖 | 在 docs/plans 保存范围和验收约定 | C:/Users/jacky/.codex/skills/writing-plans/SKILL.md |
| ios-hig-design | 新增、修改或审查 UI | 清晰层级、系统字体、克制颜色、可访问性 | C:/Users/jacky/.codex/skills/ios-hig-design/SKILL.md |
| widgetkit | 紧凑组件、悬浮面板 | 组件尺寸、信息优先级及空/失败状态 | C:/Users/jacky/.codex/skills/widgetkit/SKILL.md |
| avoid-ai-design | 页面或前端 UI 设计与复查 | 避免模板化视觉，尊重用户 Mac 风格选择 | C:/Users/jacky/.agents/skills/avoid-ai-design/SKILL.md |
| openai-docs | Codex AI 接入 | 查官方文档并核对本机 CLI 能力 | C:/Users/jacky/.codex/skills/.system/openai-docs/SKILL.md |
| systematic-debugging | 缺陷、失败或意外行为 | 先复现和定位原因再修复 | C:/Users/jacky/.codex/skills/systematic-debugging/SKILL.md |
| verification-before-completion | 交付功能前 | 核实构建、测试、真实窗口和视觉证据 | C:/Users/jacky/.codex/skills/verification-before-completion/SKILL.md |
| maintaining-handoff-docs | 实质开发完成 | 更新 HANDOFF.md 和 RUNBOOK.md | C:/Users/jacky/.codex/skills/maintaining-handoff-docs/SKILL.md |

## 边界与完成
- 用户最新授权自编任意离线HTML/CSS/JavaScript组件，界面只保留标题与功能，禁止解释/介绍文字。Core拥有有界文档、模板/撤销和避让几何，WebView2独立来源/存储不接宿主账号/工具；Tools经平台适配器搜索/下载/看图/分析/设置壁纸，实际图片上传单独确认。新客户端声明desktop_creation_available，旧字段为空不序列化。网关统一deepseek-flash，light=low、pro=max思考；临时AES-GCM续接绑定额度身份/原请求/档位/revision/调用，不持久化图片或思考。布局结合当前组件数/尺寸、像素图、模型主体矩形和实际聊天/底栏可见区，溢出整批拒绝。来源、限制及验证集中见docs/desktop-create-verification.md。


- 用户最新要求开放注册及从Aurora账号直接打开客户端网页：BrowserAccountLogin先打开带受限request的/client/，网页已登录显示自己的账号/额度并明确确认连接，未登录保留request进入登录/注册；注册普通账号独立0 Token，由管理员后续调整。ClientAccess只校验个人Cookie/Origin/CSRF并给受信任Id/Revision，BrowserLoginStore重新检查账号与期限后复用单次码/S256，HTTP不能覆盖账号身份、额度或回调。网页不持有桌面Bearer，也不声称本机保存成功；原生账号窗口继续拥有服务器地址、取消/退出及候选/DPAPI原子保存/后发布。Core/Engine/工具和聊天不读网站状态，旧认证接口兼容。此条优先于下方本机密码输入描述，现状及运行证据见docs/client-entry-verification.md和docs/gateway-runbook.md。

- 用户最新确认开放注册、初始0 Token和个人网页：AccountStore协调注册普通账号与独立TokenLedger零额度，不接受客户端指定角色/额度身份；普通写失败补偿删除刚建未用额度，双文件提交间崩溃可能保留孤立零额度，不自动给予权限。注册每来源每小时5次/全服务100次，365天light/pro零额度可登录但不可预留付费请求。管理员只修改总上限且不低于已用/预留，保留绑定/历史/有效期。ClientAccess拥有8小时内存哈希Cookie、HttpOnly/SameSite及CSRF，依账号Id/Revision与真实额度复验，只给个人用户名/额度，不暴露桌面Bearer；重置/停用/角色变更/额度撤销/到期或重启失效。网站退出仅结束当前网站会话。登录页可注册，独立入口/auth/login→/client/；桌面注册沿原单次流程回传后进入个人页，实际保存结果由桌面窗口报告。连接入口展开从Aurora账号发起的步骤，不注册自定义URL协议。服务器仍回环5284/既有SSH隧道，Core/Engine/工具/聊天不读网页会话；验证与保留项集中见docs/browser-login-verification.md。

- 用户最新要求点击账号直接打开网页并返回认证结果：桌面GatewayConnectionWindow不再收用户名/密码，显示后自动调用BrowserAccountLogin打开系统浏览器，拥有每次五分钟取消源；可取消等待后退出已有账号。BrowserAccountLogin只监听随机IPv4回环端口，验证路径/Host/state，关闭或超时Stop；网页仅回传一次性code/state，Protocol凭S256 verifier兑换原AccountLoginReply。BrowserLoginStore独立拥有五分钟内存事务/一分钟单次码、来源限流/容量/CSRF，不存密码或桌面会话；AccountStore认证只给Id/Revision，兑换时重新校验启用/版本/有效额度并签发既有会话。密码重置/停用/角色变更/额度撤销或到期使未兑换结果失效；UI晚结果不发布，保存失败保留原连接并尽力撤销未采用凭据。旧HTTP账号/令牌及管理员网站兼容，Core/Engine/工具/聊天不读授权事务。本条优先于旧桌面密码输入描述，操作、部署及验证见docs/browser-login-verification.md。

- 用户最新要求工具属于Aurora、不再依赖Codex：正式App只注册GatewayPlanner + Aurora.Tools.NativeToolRuntime，不配置网关时提示令牌入口，不回退CLI；CodexPlanner/CodexLocalTools只作为历史测试源码，正式程序集排除。Protocol的NativeToolCatalog拥有13个具名JSON工具及能力标记，旧协议兼容但新运行时不接受use_local_tools。Core与Controller既有边界保持。Aurora工具工作区内文件操作直接执行，外部文件/终端/网络/桌面由ToolApprovalWindow展示原话和完整操作按次确认；没有Codex自动审核、OS沙箱或提权。Shell拥有Windows Job进程树，Windows UIA由Aurora独立工具进程执行，20秒超时/取消结束进程，每请求结束清理控件身份。截图仅本机PNG，当前文字模型不读图；无Codex插件、图像生成或搜索引擎。此条优先于下方历史Codex回退/共享工具/自动审批描述，当前实现与验收集中见docs/native-tools-verification.md。

- 聊天栏原生窗口在初始化时一次分配至多440逻辑高度，MainWindow拥有PresentedHeight及下沿固定的ChatSurface布局，通过App注入的DesktopLayer.Reveal只更新圆角可见区域。开合过程中不修改HWND尺寸、位置、可见样式或暂停重绘；VisibleBounds返回实际显示范围供图标/底栏避让，不能使用预分配的完整HWND范围。普通组件和底栏的Place/区域路径保持；关闭清理计时器及回调，区域成功后归Windows、失败及时释放。不修改Core、规划器或持久配置；重绘原因及验证见docs/chat-redraw-visibility-verification.md。

- Core 不依赖 WPF、Win32 或 Codex。UI 通过命令修改状态，歌词源由独立适配器提供。
- Core 拥有组件状态、受约束模板记录、纯布局和模板组件动作；DesktopLookService 拥有固定路径 look.json、个人模板及底栏事务。模板经外部纯扩展后由 Controller 完整预检；保存仅接收明确的组件快照，不反向调用 Controller。DockHost 拥有自己的窗口与取消源，时钟定时器归 WidgetWindow，关闭时清理。
- 用户后续授权底栏图标点击打开、拖入固定/排序/拖出移除，并要求移除背景及名称；组件其他调整仍由单输入框 AI 驱动。DockEntries 只登记显式拖入的桌面直接入口及限定系统身份，路径留在本机，AI 仅收到 ID/名称。DockWindow 发出明确意图，DockInteractions 经外观服务更新；不移动或删除桌面文件。透明颜色键仅用于自己的底栏容器，不改变主入口/组件的既有不透明合成。标志按最新参考图使用中心位置固定的六边形和旋转的三个三角角块，四个图形围绕各自中心周期缩放以扩大空隙，共享动画时钟同步变速；动画仅归 MainWindow 请求生命周期，结束恢复大小、回位并清理，退出/关闭立即清理；旧完成回调不能恢复已结束的动画。
- 对话入口只保留单个紧凑输入框，不显示标题、状态、示例或成功回执。必要澄清和错误在框内显示，开始输入时让位。隐藏的诊断字段不作为产品内容。
- 用户后续授权点击对话标志展开/收起长文字。全文、溢出及展开状态由 MainWindow.MessageExpansion 显示层拥有；中心提示旋转/角块反转独立时钟，原请求思考动画优先。App注入DesktopLayer.Reveal更新可见区域，Core、规划与持久化不变；提交/取消/关闭清理，旧回调有代次保护。默认显示360×44深色短条，展开只增加可见高度，全文不截断。
- 用户最新要求点击标志展开聊天记录：图标始终可点击，记录视图在输入上方展开，再点收起。MainWindow.ChatHistory只拥有显示/滚动状态，ChatHistoryStore独立保存原话、真实回复/执行结果全文到chat-history.json，每条消息保存，启动恢复；不作为规划器上下文或组件配置，关闭只释放显示资源。长输入在展开时可编辑换行，必要提示全文在记录内展示；提交/取消恢复单行输入但保持用户选定的记录展开状态。宽度与下沿固定，展开总高度至多440并限制于可用屏幕，滚动旧记录时新消息不抢位置。MainWindow.ChatMotion拥有260ms可见高度过渡，快速反向从PresentedHeight衔接；收起结束才隐藏记录，期间禁用其命中。每帧只更新WPF内容和原生裁剪区域，不再调用原生缩放或WM_SETREDRAW；完成/异常/关闭清理独立DispatcherTimer，减少动画直接完成。
- 用户授权聊天面板顶部切换 Aurora-light（三个角块）和 Aurora-pro（六边都有三角形的太阳）。MainWindow.AgentVariant 拥有显示/禁用状态，AgentVariantPreferences 仅保存独立 agent-variant.txt 的 light/pro；App 注入，布局/Core不读该偏好。两种标志共享原请求时钟，按120°/60°对称回位，七个图形全部清理；请求期间禁用切换。输入行28高、纵向padding1，保持360×44并防止28高图标被24高行裁切。界面只显示Aurora品牌；用户后续授权自己的令牌/DeepSeek服务端，App将已保存档位的只读委托注入GatewayPlanner，请求开始快照。未配置gateway.json继续Codex；配置后服务端按light/pro路由，客户端不包含供应商密钥。
- Aurora.Gateway拥有DeepSeek密钥、固定模型映射、令牌哈希/有效期/权限/用量、并发和单进程账本；Protocol只依赖Core/HTTP，不拥有执行器。GatewayPlanner只返回受约束ActionPlan，继续Controller整批预检，使用独立gateway-context语义历史；不读取UI记录、不改Codex上下文。App拥有HttpClient并在退出释放，GatewaySettings拥有本机CurrentUser DPAPI凭据、地址校验及原子配置写入，兼容旧脚本文件；客户端令牌窗口只提交配置命令，MainWindow空闲时先创建候选、保存成功后再替换规划器，损坏配置可修复且不静默回退；关闭取消令牌查询、清空输入，不写聊天。配置错误/网关失败明确反馈，不静默切换；取消/超时不返回计划。API通过GatewayPlanner→ILocalToolRuntime共享本机Codex基础工具，工具执行和原生审批仍由本机运行时拥有，不声称API继承权限；详见docs/shared-tools-verification.md。服务部署于111.229.103.70回环5284，经SSH隧道访问；管理接口还要求独立密钥，未来反向代理必须封锁/admin。真实DeepSeek Key尚待用户在本机安全输入。运行、发布依赖及验证见docs/gateway-runbook.md；发布须包含协议DLL与Aurora.deps.json，不得只替换Aurora.dll。
- 用户后续要求切换时先转起来再增加角块：MainWindow.AgentVariant另有800ms切换ClockGroup，角块独立旋转，180ms后额外三个角块依次缩放/淡入，切回light反转/收回；中心固定。变换与请求时钟分开，快速反向从当前值衔接；思考开始立即清理切换，关闭移除全部切换时钟，完成回调有代次保护。开合聊天保留切换，但切换期间不叠加点击或中心提示旋转；减少动画直接采用最终形态，偏好仍先保存成功再显示。
- 对话语义上下文归PlannerConversation，每个规划器使用独立实例，保存最近至多12轮、32768字符到planner-context.json并在重启后恢复，较早长内容会缩短；不从显示层聊天集合取数据、不写desktop.json，关闭不能调用ResetConversation删除持久上下文。MainWindow通过IPlanner明确反馈实际执行结果、失败及取消；未执行的计划不能记为成功，旧请求结果不能覆盖新请求。CLI开始前保存待处理记录，恢复未结束请求明确标为结果未确认，不重放操作。历史仅用于理解本句，不覆盖审批规则。ConversationFile独立拥有版本1格式、同目录临时文件flush/原子替换/一份.bak，损坏文件保留并验证备份，失败经IPlanner/ChatHistoryStore诊断明确显示；新规划适配器也须接入持久上下文。
- 图标相关 Core 只计算网格及预检受约束动作；图标身份、Shell 标志、固定路径备份和恢复由独立 Windows 适配器负责，不写组件状态或撤销栈。AI 只获得白名单方向/间距和当前可见性摘要，不获得实际图标身份、名称或坐标。set_icons_visible必须带明确enabled布尔值，经WindowsActions→DesktopIconService→ShellDesktopIcons只改变FWF_NOICONS并读回；不以HideIcons注册表作为成功证据，不重启Explorer、不移动文件、不覆盖排列备份。取消/验证失败恢复原可见性，恢复失败明确报告。
- Aurora 的 Codex 会话按用户后续授权使用原生「替我批准」：--approve-for-me + default_permissions=:workspace，按需申请越界权限并由 auto_review 审批，启用 Shell/文件编辑/网页搜索，不改全局配置或绕过拒绝。系统任务在 Codex 工具进程内执行并读回验证；组件/模板/底栏仍输出受约束动作，由 Controller 完整预检，Core 和 WindowsActions 不接受任意 shell 文本。工具操作不进入组件撤销栈，取消/超时不假定已完成系统操作回滚。CodexPlanner 拥有持久工作区、每请求目录、进程树及事件检查；会话按 Codex 默认保留供 reviewer 分叉，不使用 --ephemeral。
- 不展示伪造的实时歌词；无歌曲时不显示歌词界面，检测到歌曲后按保存的配置恢复，暂停保留。有歌曲但缺少歌词来源时提示导入。窗口创建成功与音乐接入完成分开报告。
- 保留已有更改；临时数据在 workbook 指定的独立缓存区。最终发布输出在 artifacts/，不提交生成文件。
- 新项目维护 HANDOFF.md、RUNBOOK.md。完成单元验证后本地提交；仅对已配置的当前远端正常推送一次，失败停止，无远端则报告。

- 网关管理网站沿用服务器回环5284/SSH隧道，不修改既有80/443入口。ProviderSettings独立拥有provider.json（服务账户0600），原子写成功后发布每请求不可变快照；查询不返回Key，留空保留、明确清除覆盖旧环境种子。Engine只取快照，不依赖管理员会话或页面。TokenLedger拥有额度和最近500次UsageEvent，在同一原子提交结算，历史淘汰不减少累计用量；未知账单显示保守扣额，不声称供应商余额。AdminAccess拥有30秒一次性票据和8小时内存会话，Host/真实TCP来源必须回环；HttpOnly/SameSite Cookie写操作校验Origin+CSRF，退出/重启失效，不信任代理头。HTML/CSS/JS内嵌且无外部依赖，文本用textContent输出，密钥/令牌不写浏览器持久存储。gateway.ps1 Admin通过DPAPI管理凭据开一次性登录，根目录打开Aurora管理.cmd负责连接与打开；桌面协议和正式输出不随网站部署改变。

- 用户最新要求桌面登录改为用户名密码：新GUI只收账号/密码，管理网站用户账号绑定真实既有TokenLedger额度且不重置用量。AccountStore独立拥有版本1账号文件、ASP.NET Identity密码哈希、至多30天/5份的会话哈希与锁定；密码重置/停用撤销全部会话，退出撤销当前一份。Protocol只负责有界HTTP契约，Engine只接收受信任账本身份，不依赖密码/账号UI。登录窗口拥有瞬时密码、HttpClient与取消源，关闭取消/清空，晚响应不切换；MainWindow仍先候选/原子保存/后发布。GatewaySettings只DPAPI保存登录凭据、用户名和有效期，兼容旧令牌脚本；密码/凭据不进入聊天、上下文、模型或工具。Core、原生工具/确认和组件状态不改。管理网站继续SSH一次性票据，账号管理走现有Cookie/Origin/CSRF；不创建默认生产凭据，服务器仍回环5284/既有隧道。部署/解耦证据及真实账号/供应商验收限制见docs/account-login-verification.md。

- 用户明确要求客户端和管理员网站都用用户名密码：AccountStore共享密码/锁定、显式管理员角色及认证版本；旧版本1记录默认非管理员，不暗中提升权限。AdminAccess只拥有8小时内存Cookie/CSRF，每请求读回账号启用/管理员/版本；密码重置/停用/角色变更使桌面凭据及网站Cookie失效。首次无管理员时，SSH独立维护密钥签发30秒票据，仅换10分钟首次设置Cookie，不能读管理数据；用户自行设置密码，已有管理员后票据关闭，普通网站入口不再自动登录。管理员可无桌面额度，首位可明确关联现有有效额度以同一账号登录客户端，已有绑定不更换/重置用量；最后启用管理员不可停用或降权。网站首次设置不运行20秒管理刷新。旧可信Bearer维护脚本兼容，Core/工具/客户端UI与配置不读角色。此条优先于前述管理员票据自动登录说明；运行、验证及真实生产凭据待设置的限制见docs/admin-password-login-verification.md。
