# Aurora Windows 规则

继承根 [AGENTS.md](../AGENTS.md)。.NET 10 / WPF；先按下列任务索引读取相关文档，其他文档无需加载。

## 当前约束
- 正式 App 使用 GatewayPlanner + Aurora.Tools.NativeToolRuntime，不依赖或回退 Codex CLI。Core 不依赖 WPF/Win32/Codex；Protocol 不拥有执行器；Controller 对受约束动作整批预检。工具操作不进入组件撤销栈，取消不代表系统操作已回滚。
- Aurora 工作区内文件操作直接执行；输入框权限菜单提供「逐次确认 / 一键批准 / 完全访问」。默认外部文件、终端、网络、桌面和图片上传逐次确认；一键批准只自动批准普通操作，重大风险和未核验脚本仍单次确认。用户2026-10-18授权新增完全访问：仅本人在本机界面主动选择，已授权任务内包括脚本和风险分类在内的工具操作自动批准，已有待确认操作可在确认窗口清理后继续；已完成的拒绝不重放。三种模式仅本次运行有效，关闭/重启恢复逐次确认；模型和API不能开启或修改权限，路径、参数、身份、取消及操作超时验证保持。不得声称具有 Codex 自动审核、OS 沙箱或提权。
- 「登录」先选账号或 API key；账号统一使用Aurora空间身份，取消独立注册/密码/绑定，浏览器走单次码/S256。登录中心独占密码和令牌签发，本站配置owner角色，网关保存UUID对应的额度投影与本地会话，key不增加额度。用户2026-11-02授权本地会话：`AURORA_LOCAL_SPACE_SESSIONS=true`时仅登录读取身份，普通请求本地验证，安全变更由签名异步通知持久撤销，owner使用本站独立版本同步；默认关闭保留旧在线复验。恢复始终在线验证当前空间密码，不绕过封存内核。具体见[统一账号](docs/unified-space-accounts.md)。连接采用候选→DPAPI 原子保存→发布，失败保留原连接，晚结果不发布。凭据不进聊天、模型、工具或浏览器持久存储；Engine/工具不读网站状态。
- 恢复内核 `src/Aurora.Recovery/` 封存：未经用户明确授权，不改源码、项目、Frozen.targets、内核 AGENTS 或绕过摘要校验。恢复须复验当前客户端账号密码，安全适配器及 AccountStore 契约不得降级为专用/离线密码、旧令牌或 UI 标志；备份/日志不开放给 Aurora 文件工具。
- 对话不设人工轮数/字符/工具窗口/固定输出 Token 上限，窗口与输出依据供应商 /models；额度、工具身份/审批/参数和操作超时仍保留。显示历史、规划上下文、长期记忆独立；新对话先原子归档，长期记忆仅接受本句用户原话中的长期指令/喜好及明确更正/遗忘，拒绝代码、工具输出、凭据，保存失败不发布。
- 整桌整理先询问风格；确认后默认风格壁纸、真实最近至多 8 个软件底栏、隐藏图标、习惯组件及任务栏自动隐藏，附加要求优先，结束报告实际结果。近期入口经本机完整目标确认，路径不进模型；不移动/删除桌面文件，不足 8 个不凑数。
- 自编组件允许离线 HTML/CSS/JS；WebView2 来源/存储隔离，不接宿主账号/工具。布局避开主体及聊天/底栏实际可见区，溢出整批拒绝。网关由管理员配置模型接入与 light/pro 推理等级，旧配置默认 deepseek-flash / low / max；兼容旧客户端能力字段，图片/思考不持久化。
- Light聊天保持紧凑单输入框；标志展开历史，显示记录不充当规划上下文。2026-10-19用户要求删除Pro专用源码、界面、项目会话、Office/PDF工作模块及拉杆依赖，Windows仅提供Light；旧Pro用户文件保留，网关旧客户端/Mac协议兼容独立保留。开合只改WPF内容和原生裁剪，不暂停重绘。避让用VisibleBounds；关闭/取消清理资源，旧回调不得复活结束状态。
- 不伪造歌词或组件实时数据；无歌曲隐藏歌词，暂停保留，缺歌词源提示导入。

## 按任务读取（路径相对 win/）
| 任务 | 当前文档 |
| --- | --- |
| 构建、启动、当前交接 | [RUNBOOK](RUNBOOK.md)、[HANDOFF](HANDOFF.md) 的相关章节 |
| 发布、更新、回退 | [服务器流程](docs/server-release-workflow.md)、[更多功能/更新](docs/more-functions-verification.md) |
| 登录、注册、个人 key | [API key/双入口](docs/api-key-login-verification.md) → [浏览器授权](docs/browser-login-verification.md)、[个人入口](docs/client-entry-verification.md) |
| 多模型接入、推理等级 | [多模型配置与验证](docs/model-routing-verification.md) |
| 管理员、网关、额度、密钥 | [网关运维](docs/gateway-runbook.md)、[管理员密码](docs/admin-password-login-verification.md) |
| Mac/Windows共用账号、key和额度 | [共享身份部署](docs/mac-shared-account-deployment.md)：Windows独占账本，Mac仅用受保护回环契约；不共用文件 |
| 原生工具、进程与审批 | [原生工具](docs/native-tools-verification.md)、[一键批准](docs/one-click-approval-verification.md)；图片/搜索新增能力见下一行 |
| 自编组件、图片、壁纸、模型档位 | [桌面创作](docs/desktop-create-verification.md) |
| Light单一客户端与Pro代码移除 | [移除验证](docs/light-only-verification.md) |
| 整桌整理、最近软件 | [整理契约](docs/desktop-organization-verification.md) |
| 记忆、归档、模型窗口 | [记忆库](docs/memory-library-verification.md) |
| 恢复相关（先核授权） | [恢复验证](docs/recovery-verification.md)、[内核规则](src/Aurora.Recovery/AGENTS.md) |
| 聊天、标志、动画、模板、底栏、图标、歌词 | [显示与桌面契约](../docs/agent-guidance/desktop.md) 中对应小节 |
| 旧版本兼容、决策溯源 | [历史索引](../docs/agent-guidance/history.md)；旧文档不能覆盖当前规则 |
