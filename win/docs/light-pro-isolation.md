# Light / Pro 模式隔离（2026-10-15）

用户确认同一Aurora程序内切换，数据和能力独立。Light负责日常问答、网页/软件、文件整理、桌面美化；Pro负责项目源码、终端、调试、测试和构建。模型与推理等级仍由管理员配置。

## 数据与边界

- `%LOCALAPPDATA%/ClearDesk/light/`：Light聊天、语义上下文、记忆、人格、任务、草稿、独立浏览器数据及`agent-workspace/`。
- `%LOCALAPPDATA%/ClearDesk/pro/`：Pro独立会话数据及`agent-workspace/`工作成果。Pro不创建Light浏览器、桌面自动化、壁纸或整理适配器。
- 根目录继续拥有账号/额度连接、桌面设置、窗口偏好及恢复日志。旧版根目录混合历史/记忆/工作文件原样保留，不猜测模式、复制到双侧或删除；新模式初始历史/记忆为空。
- `AgentModePaths.cs`集中定义路径；App组合层按固定模式创建planner及独立工具实例。切换前读取目标记录、保存当前草稿，模式偏好保存成功后发布；目标损坏时保留当前模式/草稿。请求忙碌时不切换。
- `AgentRolePolicy.cs`拥有角色提示和工具/计划校验；网关过滤工具schema并校验返回，本机planner在工具/桌面控制器执行前再次校验。Pro桌面ActionPlan被拒绝，Light不提供Pro工作工具；Light保留经原有审批执行的文件/终端操作，角色划分不是OS沙箱或脚本语义分类器。

## 验证与限制

- `dotnet run --project win/tests/Aurora.ModeChecks/Aurora.ModeChecks.csproj -c Release -- <隔离输出>`：12项通过，覆盖历史/记忆/任务/路径隔离、旧历史保留、跨模式私有数据及本机越界拒绝。
- `Aurora.exe --mode-smoke <隔离输出>`：真实WPF 5项通过，覆盖双向草稿/历史恢复、模式持久化及目标损坏失败保留；不代表连续动效视觉验收。
- `dotnet run --project win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release -- --roles <隔离输出>`：15项通过，覆盖Pro编码提示/工具schema、供应商越界工具及桌面计划拒绝、Light看图/桌面能力、思考续接和超时计费边界；模拟供应商。
- 完整网关回归462项通过；随后最终角色提示及新增断言由上述15项专项复验。独立源码快照Desktop Release构建0警告/0错误。共享工作区首次构建被进行中的项目栏/附件改造缺失入口阻塞；入口补齐后的共享构建通过。
- 未真实供应商编码验收、未部署网关、未发布或替换现用客户端。服务端提示/过滤部署后才生效；新版客户端本机越界拒绝不依赖新版服务器。
- 本任务源码提交`657ff1b`已在main；其实际提交快照再次完成Desktop Release零警告/零错误构建、12项模式隔离、5项WPF切换和15项网关角色专项。提交不包含并发项目栏改造；后续文档提交不改变已验证源码。

## 并发项目会话兼容

`aurora-project-chats-01a13aed`任务拥有项目栏/多对话代码。共享工作区补上模式兼容hunk：项目hub仅Pro接管输入/显示；切换保存Pro会话草稿，抑制过渡文本回写，迟到回调不得写入Light；账号更换同时重建Pro会话和当前Light planner。这些hunk依赖其未提交文件，应随该任务验证/提交，不混入本任务独立提交。

已核对该聊天中用户明确“允许”的协调授权，向其交接源码SHA和边界。App、MainWindow.ProjectConversations及GatewayConnection后续集成由该任务接管，本任务不再并发编辑。

该任务的App工厂须将项目注册/会话数据放到`AgentModePaths.DataRoot(dataRoot, AgentVariant.Pro)`下；项目planner固定Pro，长期记忆使用Pro根，不能重接根目录或Light记忆。真实工作目录继续由用户选择，配置/凭据保护覆盖整个ClearDesk根。须补测绑定hub后的模式切换、回调隔离和账号更换；本任务无hub探针不代表这一集成完成。

## 解耦复查

### 2026-10-15 Pro请求的桌面快照隔离

已有Light自编组件时，Pro运行时不声明桌面创作能力，但GatewayPlanner原先仍发送共享桌面快照，导致本机GatewayValidation在HTTP发送前抛出“客户端未声明自编组件能力。”；之后普通消息也因相同快照继续失败。

GatewayPlanner现按请求开始时固定的Pro模式投影空Widgets数组，保留版本/修订；Light继续发送完整快照。真实Controller状态、组件文件及账号不变，协议和服务端能力检查不放宽，Pro生成SVG仍走项目文件工具。

Aurora.ModeChecks新增双向上下文及重开隔离、已有组件下SVG/追问/普通聊天、原快照保持和Light能力保持回归，共19项通过。修复前同一SVG回归在GatewayValidation.Request第69行复现截图异常。Desktop Release构建0警告/0错误。测试使用模拟网关，未代表真实模型已生成SVG。

解耦复查通过：只在Planner请求边界投影，未新增共享可变状态、存储写入或反向依赖；已有Light/Pro历史、记忆、任务和草稿独立路径保持。

独立输出的真实WPF模式切换5项、项目会话52项及AgentLoop 131项通过；自包含单文件候选经deliver-candidate的原生工具/连接/消息三组验证通过。源码`52ed142`已在main并正常推送origin/main；该main提交再次完成19项模式回归，最终单文件候选三组验证通过（48.22秒）。

正式目录`C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`已安装`2.0.2+52ed142`，PID42696响应正常且主窗口可见。旧进程PID41692仅因托盘隐藏导致MainWindowHandle为0；按正式路径及唯一标题Aurora-pro枚举确认隐藏主窗口后发送正常WM_CLOSE并成功退出，未强杀。安装器完成受限ACL的完整程序/数据备份、替换前后摘要校验及启动验证（57.45秒），数据摘要一致。备份保存在`%LOCALAPPDATA%/AuroraDeploymentBackups/client-install-88085aba2e8d407abfde78ab94676518/`。最终候选、模式/WPF检查及安装回执集中在`win/artifacts/light-pro-isolation/pro-widget-capability-20261015/`；未部署服务器，真实模型SVG输出未验收。

本任务独立范围通过：模式路径、角色策略、存储、执行器实例和UI选择分属明确所有者；不修改账号/桌面设置，无反向依赖或全局cwd，App统一释放工具。账号、额度、桌面及一键批准策略保留应用级共享；并发项目会话最终集成以上述补测为准。
