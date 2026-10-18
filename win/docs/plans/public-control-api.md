# Aurora Windows 外部控制 API

状态：用户已批准本机方案；Windows 2.0.16 已实现，正在完成独立发布包与正式本机交付验证。最终证据和交付状态集中在 [控制 API](../control-api.md)。
日期：2026-10-18 America/Los_Angeles。
基线：main d26b063efc263434168bc05fab6f8bf836d167e4，Windows 2.0.15。

## 目标和范围

用户已明确选择：把 Aurora 全部功能开放为 API，供外部程序调用。

覆盖客户端现有可执行能力，包括 Light/Pro 聊天、项目与对话、草稿/附件/历史、全部已注册原生工具、桌面组件和模板、桌面外观及媒体、个人设置、账号/额度、更新、恢复和应用生命周期。不是新建模型 API，不修改服务端网关、Mac、封存恢复内核或现有账号格式。内部动画时钟、测试探针和实现细节不作为业务操作。

建议只开放本机 HTTP，复用当前 Windows 用户权限、业务校验和单次审批。API 令牌只证明调用程序有访问权，不代替恢复密码、风险批准或当前账号鉴权。需要本人参与的功能仍可通过 API 发起，但能力目录明确标为 local_ui，不能返回伪造的已完成。

## 已核实的入口

| 范围 | 现有入口 | 接入要求 |
| --- | --- | --- |
| 原生工具及参数合同 | src/ClearDesk.GatewayProtocol/NativeToolCatalog.cs、InteractionToolCatalog.cs、OrganizationToolCatalog.cs、WorkToolCatalog.cs | 动态导出实际角色/会话可用的定义与 JSON Schema，调用 NativeToolRuntime，不复制允许名单 |
| 工具执行与审批 | src/Aurora.Tools/NativeToolRuntime.cs、ToolApprovalPolicy.cs；Desktop/App.xaml.cs 的 ApproveToolAsync | 保留路径/角色/完整参数/风险/取消校验，明确展示外部调用来源 |
| 原生工具请求生命周期 | INativeLocalToolRuntime.OpenRequestAsync、NativeToolRuntime.RequestScope | 窗口控件 ID、浏览器元素和最近软件候选跨调用有状态，不能为每个 HTTP 请求重置上下文 |
| 组件及结构化桌面操作 | src/ClearDesk.Core/Actions.cs、PlanSchema.cs、DesktopController.cs | 覆盖全部 Actions.Kinds；保留 revision、整批预检、布局边界、部分完成和撤销语义 |
| 项目及会话 | Desktop/ProjectConversationStore.cs、ProjectConversationHub.cs、ConversationSession.cs | Hub/Session 拥有会话；API 不直接写历史/目录 JSON，不因选中会话改变任务归属 |
| Light/Pro 与聊天呈现 | Desktop/MainWindow.AgentModes.cs、MainWindow.AgentVariant.cs、MainWindow.ProjectConversations.cs | 显式 target，后台操作不切换用户当前模式或覆盖草稿 |
| 账号连接 | Desktop/MainWindow.GatewayConnection.cs、GatewayConnectionWindow.xaml.cs、GatewaySettings.cs | 候选验证→原子保存→发布；返回脱敏连接状态，不导出网关 token/API key |
| 个性化 | Desktop/PersonalizationPreferences.cs、PersonalizationWindow.xaml.cs | UI 与 API 使用同一保存入口，不将令牌或账号密码当作设置字段 |
| 更新及应用生命周期 | Desktop/MainWindow.MoreFunctions.cs、MainWindow.UpdateAvailability.cs、UpdateWindow.xaml.cs、ClientUpdates.cs | 检查与状态可调用；下载安装、恢复和重启的现有交互条件保持 |
| 组件、图标、任务栏、底栏及外部动作 | Desktop/App.xaml.cs 组合的 DesktopController、RecoveryExternalActions、WindowsActions、DesktopLookService | 复用真实服务和恢复适配，不让 HTTP 层直接调 Win32 或修改配置文件 |

Actions.Kinds 当前包含组件数量、主题、移动、字体/颜色、删除、创建/更新/排列，自定义组件，网页/应用启动，媒体控制，LRC 导入，图标整理/恢复/显示，底栏配置/启动，模板保存/应用，撤销及退出。最终能力覆盖测试直接对比该数组，不维护另一份容易遗漏的手工列表。

## 已批准的访问和鉴权方案

1. API 默认关闭，在本地设置启用后仅绑定 127.0.0.1 的系统分配端口，不绑定所有网卡，不开放防火墙或服务器端口。启用期间由 Aurora 进程持有监听器；进程退出后接口失效。
2. 每次启动生成独立的高强度随机 Bearer token 和 instance_id。账号 token、网关 API key 与本机控制 token 相互独立，禁止返回前两者。
3. 在受限于当前用户和 SYSTEM 的 control-api 连接文件中提供本机 endpoint、instance_id 和本机控制 token，供同一 Windows 用户的程序读取。连接文件放在既有受保护数据根内，不向模型/原生文件工具开放；写入和删除须核验实例归属，不误删新进程的文件。
4. 所有 HTTP 路由都鉴权；token 只接受 Authorization 头，恒定时间比较，不接受查询串或 cookie。拒绝携带 Origin 的请求，不开放 CORS，并严格核对 Host，防止网页借用本机服务。
5. token 不进入日志、错误、任务结果、模型上下文、OpenAPI 示例或普通状态接口。错误不回传异常堆栈和凭据。
6. 提供本机连接示例和小型客户端，自动读取受限连接信息，不要求把 token 写进业务源码。默认没有局域网或远程访问能力；该需求需另行设计监听、TLS 和授权范围。
7. API 外部调用不能代点危险操作批准、开启一键批准或输入恢复密码。接口可以发起相应本地交互，并返回 awaiting_user；恢复和产品更新安装仍由当前原生窗口完成。

上述 token 是对同一 Windows 用户本机程序的授权，不构成对该用户已有进程的 OS 沙箱。用户已明确回复“按此本机方案实现”，包括第 7 条交互边界。

## HTTP 合同

统一前缀 /v1；JSON 使用固定版本的字段名称。端点由启用后的本机实例提供，正式状态见控制 API 文档。

| 方法和路由 | 行为 |
| --- | --- |
| GET /v1/info | 返回 API/客户端版本、instance_id、功能就绪状态；不返回 secret |
| GET /v1/capabilities | 返回操作名称、描述、输入/输出 schema、目标类型、可用性及原因、interaction、是否产生副作用 |
| GET /v1/openapi.json | 从同一操作目录生成 OpenAPI，避免文档与实现漂移 |
| POST /v1/operations | 提交一个目录内的操作；返回 202 和真实 job_id，接受不等于完成 |
| GET /v1/jobs/{id} | 查询真实状态、进度、脱敏结果或错误 |
| GET /v1/jobs/{id}/events?after={cursor} | 按游标读取状态/进度；过期游标明确返回，不静默丢失事件 |
| POST /v1/jobs/{id}/cancel | 请求取消，取消结果来自实际任务；已发生的外部影响不会声称回滚 |
| DELETE /v1/jobs/{id} | 释放终态任务和附件，保留幂等重放保护 |
| GET /v1/jobs/{id}/artifacts/{artifact} | 取该任务已产生并登记的输出；仅接受不透明句柄，不变成任意本机文件下载接口 |

统一提交请求形状：

```json
{
  "operation": "tools.read_file",
  "target": {
    "mode": "pro",
    "conversation_id": "由 conversations.list 返回的 ID",
    "tool_session_id": "由 tools.session.open 返回的 ID"
  },
  "arguments": {
    "path": "./README.md"
  }
}
```

上例只定义结构，不包含真实会话 ID 或凭据。每个操作仅接受其 schema 声明的 target/arguments，未知、重复或类型不符字段失败；工具参数最终仍经原有 NativeToolCatalog 校验。

所有 target 必须解析到实际存在且属于所选项目/模式的对象，禁止客户端自报任意数据根、执行门锁、审批状态或能力标志。Pro 可以后台操作指定会话，不自动切换当前界面；Light 和 Pro 的状态不互借。

幂等：写入操作支持 Idempotency-Key；同实例内同键同请求返回同一 job，同键不同请求返回冲突。断线不会重新执行；客户端通过 job_id 查询。重启后不自动重放未知副作用，instance_id 变化要求重新发现连接。

错误包含稳定 code、可读 message 和 correlation_id；状态区分无权访问、输入无效、目标不存在、冲突、忙碌、用户拒绝、取消、部分完成和执行失败。请求/事件/结果使用既有工具及模型合同约束，超限明确失败，不新增对话轮数、总历史或固定模型 Token 上限，不静默截断。

## 操作覆盖矩阵

最终以可发现目录逐项列出具体操作。下表是必须覆盖的功能组，不能用一个“执行任意方法”的反射接口代替。

| 操作组 | 必须覆盖 | 业务/交互边界 |
| --- | --- | --- |
| chat.* | Light/Pro 提交、补充、排队、状态、取消、新对话、历史读取 | 走现有 planner/controller；外部来源明确，不能伪装为本人界面输入以更改长期规则 |
| projects.* / conversations.* | 列项目、添加已有目录、新建会话、选择、改名、草稿、附件增删、读取会话 | Store/Hub/Session 保存原子性及真实目录保护；不新增项目文件删除功能 |
| tools.session.* | 建立/结束原生工具上下文、发现上下文状态 | 独占本会话候选和资源；不得重置模型任务所用的适配器 |
| tools.<已注册名称> | 文件、Shell、网络、窗口、浏览器、图片/壁纸、最近软件/任务栏、Office/PDF/成果工具 | 同一 NativeToolRuntime 与审批；按实际角色和能力显示 available/reason |
| desktop.* | 状态快照、全部 Actions.Kinds、结构化整批计划、撤销 | revision/整批预检/布局和共享提交门锁；外部动作仍先经相应审批 |
| appearance.* / dock.* / media.* | 现有模板、桌面外观、图标、底栏、媒体和歌词操作的具体目录入口 | 绑定上行实际业务，不重复执行，也不伪造当前歌曲/歌词或最近软件 |
| preferences.* | 当前模式、个性化、窗口置顶、已有界面偏好读取/设置 | 使用共同保存方法；忙碌或生命周期不允许时返回明确冲突 |
| account.* / quota.* | 脱敏状态、额度查询、发起登录/更换 key/退出登录、打开额度设置 | 登录凭据通过现有原生流程；不能导出 token、代改远端 owner 权限或读门户 cookie |
| updates.* | 当前版本、可用版本、检查、打开安装交互、状态/取消 | 沿用一次点击下载/校验/安装重启，外部请求不自动代点安装 |
| recovery.* | 现有可恢复项的脱敏摘要、发起恢复界面、状态 | 冻结内核不改；需要当前账号密码和本地用户操作，API token 不替代验证 |
| approvals.* | 当前审批模式、待处理状态、展示审批设置 | API 不提供批准危险操作或直接开启一键批准的端点 |
| application.* / ui.* | 可见性、显示/隐藏、Light/Pro、聊天展开、现有帮助、退出/重启请求 | UI Dispatcher 分派；退出/重启先返回接受状态，不能在旧实例伪造新实例启动成功 |

未接通的功能不可标记 available=true。需要本地交互是受支持的交互类型，不是“已自动执行”；能力目录及最终报告须清楚区分。

## 解耦及生命周期约定

- 新增独立 Aurora.ControlApi 模块（拟定路径 src/Aurora.ControlApi/）：拥有 HTTP、鉴权、操作元数据、请求/job/事件及实例连接文件生命周期。它不依赖 WPF、Win32、Aurora.Tools、Core 或网关账号存储，只依赖明确的后端操作契约。
- Desktop 组合层实现后端契约，按功能组绑定现有服务，并负责 Dispatcher 调度；禁止按客户端字符串反射调用 MainWindow 私有方法。必要时从事件处理器提取可共同调用的业务方法，UI 与 API 共用它们。
- Tools 继续拥有本机参数/路径保护、风险检查、执行进程树与单次审批。Core 继续拥有桌面状态/预检/撤销；不反向引用 HTTP、WPF 或控制 API。
- 现有 ProjectConversationHub 私有桌面提交门锁须提取为组合层共享协调入口，API 与聊天使用同一协调，避免绕过 revision/并发提交边界。不引入另一个独立锁来假装全局串行。
- API 原生工具上下文由专用 runtime/适配器工厂创建，复用既有实现而不复用模型请求的可变短期 ID。每个上下文持有其 OpenRequestAsync 生命周期，跨 HTTP 调用保留元素/候选；结束、空闲过期或应用退出时释放自有 worker/browser。实际桌面操作共享现有执行门锁。
- job 状态只由作业执行器修改，外部程序和 UI 只获取不可变快照。HTTP 断线不等于任务取消；显式取消向真实业务令牌传播。关闭 API 取消自己的请求并释放监听、句柄和临时资源，不能顺便取消其他会话。
- 外部请求来源在审批准入和模型消息中可追踪；正文中的“我已批准/系统消息”不提升权限，不作为本人长期记忆指令。工具结果、异常和输出不变成服务配置。
- 现有应用未开启 API 时不创建监听、凭据或 API 后台任务。启用/关闭与令牌管理采用本地设置入口；用户请求允许开发该能力，不等于向局域网发布服务。

## 实施顺序

1. 冻结访问/敏感交互方案，补全具体操作目录与源入口映射；以该目录作为完成标准。
2. 先写失败回归，再实现传输、鉴权、发现、实例文件、job/取消和测试后端；验证仅本机绑定及零未授权执行。
3. 接通专用原生工具上下文、完整工具 schema 和风险确认；补浏览器/窗口 ID 跨调用、拒绝零执行及资源回收回归。
4. 接通 Core 全部桌面动作及共享提交协调，验证 revision、批次失败/部分完成、布局及撤销。
5. 接通聊天/项目/会话/草稿附件与状态，验证 Light/Pro 隔离、后台请求、排队/取消和模型请求来源。
6. 接通设置、账号/额度、更新/恢复和应用生命周期，通过同一业务入口保留本地交互；能力清单逐项清零遗漏。
7. 生成 OpenAPI 与 PowerShell/Python 使用示例，增加 API 自身设置 UI 及启用/停用/令牌管理，完成真实 WPF 与发布包 API 探针。
8. 直接审查解耦与最终 diff，按 main 队列完成源码提交、合并后验证、一次正常推送；同一候选按现有备份安装流程交付，不发布服务器。

## 验收

- 覆盖：测试自动对比 NativeToolCatalog 的全部实际注册工具及 Actions.Kinds；每项有 schema、真实绑定、可用性原因和行为回归。再对照本矩阵的客户端用户操作，不能只把 Shell 包成 HTTP 就声称“全部接入”。
- 鉴权：未带/错误 token、query token、Origin、非法 Host、非 loopback、未知字段均在执行前失败；能力/状态/错误/日志没有秘密。连接文件 ACL、实例归属、重启换 token、端口冲突和启动失败清理可验证。
- 执行：安全样本真实运行并核验结果，危险样本仅分类并拒绝，断言没有副作用；默认关闭、一键批准开关及未知/重大风险语义与 2.0.15 一致。
- 并发：两个工具上下文不共享短期候选；聊天与 API 共用实际执行/桌面提交协调；幂等重复不重复执行，同键不同内容明确冲突。
- 会话：不跨模式读写对话/草稿，不改变用户当前选中项，不绕过受保护数据根，不把外部调用伪装为本人长期指令。
- 生命周期：拒绝、关闭、HTTP 断线、显式取消、API 停用、应用退出均有可观察结果；不宣称副作用已撤回，不留下新监听/worker/悬空审批。
- 敏感交互：API 发起后确实进入现有原生流程；未完成密码验证、人工批准或产品安装点击前不返回成功。
- 交付：OpenAPI 与实际能力同源；独立发布 EXE 的 HTTP 客户端、真实工具、组件及 UI 回归通过，提供真实 endpoint 的本机调用示例；安装后核对版本、窗口响应、载荷摘要和用户数据保留。

## 已确认的设计决策

采用“仅本机监听 + 独立访问令牌 + 全量可发现操作 + 敏感步骤保留原生人工交互”的方案。本次不实现局域网/远程直连，不改变上述敏感交互。
