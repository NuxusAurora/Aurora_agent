# 流式当前动作与插话调整（2026-10-14）

## 实际活动状态修复（2026-10-18）

Windows 2.0.12 客户端将旧网关的 `connecting` 显示为“正在等待模型回复”，同一流内去重并忽略后续迟到的 connecting。GatewayPlanner 在每次请求内独立维护短状态：首轮等待回复、工具后等待模型处理工具结果、纠错等待修正；只有收到供应商 thinking/planning 或网关 checking 才显示思考、生成回复或检查模型结果。兼容旧 JSON 网关及原四种活动码，无需部署服务器。

工具状态按真实调用入口显示读目录、读文件、写文件、修改文件、执行命令、等待命令结果、文档创建/修改/导出等；失败批次中跳过的工具不发布执行状态。相同连续状态不重复通知，状态不含模型文本或工具参数；取消后拒绝后续通知，下一请求重新开始。UI沿用一条临时状态行，不新增说明或动效。

回归先确认旧实现不满足“去重且不退回连接阶段”。修复后 `Aurora.AgentLoopChecks` 146项、网关流式专项24项、实际WPF流式/插话20项通过，Release客户端零警告零错误。新增 `ActivityProgressChecks.cs` 覆盖旧网关重复/迟到事件、连续读文件、工具续接和纠错专属等待、隐私、取消及请求隔离；`StreamingSteeringProbe` 验证六种模型/工具阶段复用同一可见状态行，截图已目检，短状态完整清晰。

解耦复查通过（GatewayStreaming→GatewayPlanner→既有Light/Pro状态回调）：Protocol只解释封闭活动码并拥有单个响应的去重；Planner拥有请求上下文与工具执行阶段，UI不读取协议或工具内部状态。无新增共享可变状态、存储格式、订阅或反向依赖；原取消/关闭及错误校验保持。持久证据目录为 `win/artifacts/actual-activity-20261018/`。

已排队并入main `7f7eb9e1bb0b01eeb4f257e374362c141484a33a`，在主工作区该实际提交上通过146项任务循环、24项网关流式回归及提交差异检查。正式自包含单文件为 `2.0.12+7f7eb9e`，216909489字节，SHA-256 `D36D28156118B279DB8D68B241DBB5015FD9B9ACF3844D91D8037E03C4BD437C`。同一载荷通过原生工具29项、登录54项、既有消息界面回归和20项WPF状态/插话检查；正式包状态截图已目检。

使用既有 `install-client-candidate.ps1` 完成本机安装和启动：正式路径 `C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，PID28192，进程响应及可见窗口核验通过，启动前用户数据摘要保持。首次安装在等待旧进程退出30秒后安全停止，未替换程序；旧进程随后正常结束，再执行同一安装入口成功，未强杀进程。用户按Esc停止界面自动操作后未再调用Computer Use。完整受限ACL备份为 `client-install-d0e7b0655cb8404e8b9a2e40c500950b`，保留策略成功保留最近两份完整可恢复备份；首次退出失败留下的未知/未完成备份保持。真实供应商长任务使用留待日常体验，自动验证使用隔离模型/工具，无收费调用；未部署服务器。

Windows 源码支持持续显示当前动作；执行中直接在原输入框输入新要求并按 Enter，停止旧方向的后续操作，等待当前请求及工具清理，再结合原目标、实际结果和最新原话重新规划。多次快速插话按原顺序合并。取消、暂停和关闭会清空待续接插话；已完成的系统操作不会自动回滚。

## 入口与行为

- 网关仍使用 `POST /v1/plan`。新客户端通过 `Accept: application/x-ndjson` 协商进度；旧客户端保留 JSON。旧网关返回 JSON 时新客户端也可正常工作，但没有模型阶段的流事件。
- GatewayStreaming 只接受 connecting/thinking/planning/checking 四种状态码，完整结果才进入现有计划、工具参数、能力与记忆校验。ProviderStream 私下拼接供应商 SSE、工具参数和用量；思考文本、未完成 JSON 和工具参数不进入进度。旧协议、供应商完整用量结算和私有思考续接保持。
- GatewayPlanner 在每个模型请求、实际工具入口发布短状态。DesktopController 在整批预检后按动作顺序发布当前动作种类；Core 不认识 WPF、供应商或工具运行时。
- MainWindow.Activity 更新一条临时记录和紧凑入口。输入保持可编辑；临时进度不写聊天历史，终态删除临时记录。已有实际结果、必要澄清及错误保持可查看。界面沿用当前深色短条、字体与间距，没有新增介绍、按钮或动效。
- TaskJournal.Steer 保持原任务身份和已确认步骤，追加最新用户要求。未知操作及待验证状态保留，续接先重新观测同一目标；没有重放旧工具身份。旧执行报告不能结束调整后的任务。
- 每个进度回调绑定请求实例、取消状态及是否仍接收进度。插话需等待旧工具 scope 释放；终态和关闭拒绝旧回调。候选只在隔离目录构建，未替换、重启现用客户端或部署服务器。

## 复建与验证

从仓库根执行，所有目录使用本任务独立路径：

```powershell
rtk proxy dotnet build win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <独立构建目录> -v quiet
rtk proxy dotnet run --project win/tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj --artifacts-path <独立构建目录> -- <独立数据目录>
rtk proxy dotnet run --project win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj --artifacts-path <独立构建目录> -- --streaming <独立数据目录>
rtk proxy dotnet run --project win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj --artifacts-path <独立构建目录> -- <独立数据目录>
rtk proxy dotnet <独立构建目录>/bin/ClearDesk.Desktop/release/Aurora.dll --streaming-steering-smoke <独立数据目录>
```

专项覆盖：结果返回前可见进度、UTF-8/传输碎片、工具参数拼接、OpenAI独立用量块、DeepSeek结束块用量、提前断流、错误用量、错误选项、输出截断、供应商错误、请求取消、额度释放及旧 JSON；插话保留目标/顺序/已完成步骤、未知结果同目标观测、旧执行回执隔离；实际 WPF 连续插话、等待清理、旧回调、记录持久化、展开输入、取消与关闭。

任务分支验证：24 项流式专项、99 项任务循环、14 项实际 WPF 交互通过；完整网关 451 项通过；Release 客户端构建零警告零错误。界面截图已实际查看：紧凑入口短状态清晰，展开记录只有一条当前状态，输入及标志正常。供应商使用隔离模拟，未消费真实账号 Token；真实供应商、生产代理链和手动更新后的正式客户端仍待发布后验收。

必要证据集中保存到主工作区 `win/artifacts/verification/streaming-steering-20261014/`，不纳入 Git；源测试随本次提交保存。合入 main 的实际检查结果见该目录 `main-*` 报告。

## 解耦复查

通过（范围为本次及直接调用链）：Core 只提供可选计划进度回调和插话命令；Protocol 定义流事件/读流及计划校验，未拥有执行器；Gateway 拥有供应商 SSE、额度和传输；Planner/TaskJournal 拥有任务续接与真实步骤；WPF 拥有临时显示行和待输入队列，未穿透任务内部状态。无新增反向依赖、全局事件总线或订阅清理责任。输入可替换 HttpMessageHandler、工具运行时、存储和界面 fixture 独立验证。取消、提前断流、关闭、未知效果与旧回调分别有行为证据。

## 1.0.7 客户端与配套网关已发布（2026-10-14）

源码快照为已提交、推送且干净的 main `cf754522c57a202ff8372f576789a3dbd666d3f6`，包含流式当前动作、插话和一键批准。Windows 1.0.7完整自包含单文件为167941820字节，SHA-256为 `00647a9c7fd23c2d587c4b47c4441a235469294aec8d592add7723456a08b8a0`；Linux x64完整网关校验清单覆盖343文件。候选与成功回执集中在 `win/artifacts/client-updates/1-0-7-streaming-20261014/`，不纳入 Git。此前未部署的说明属于开发阶段，以本节发布状态为准。

从该快照的正式单文件执行隔离验收：流式/插话14项、审批9项、菜单/更新34项和Windows PowerShell安装助手23项通过。Release版本复验为1.0.7.0；功能代码与已完成的99项任务循环、24项流式和451项网关回归保持相同。安装助手首次用PowerShell 7遇到Add-Type不支持编译exe的环境限制，随后按脚本要求使用Windows PowerShell通过；未修改安装助手或现用客户端。

部署顺序为网关→客户端，均使用固定发布入口，退出码0。网关当前目录为 `/opt/aurora-gateway/releases/aurora-gateway-upload-streaming-20261014-cf75452`；健康为ok，脚本确认原数据摘要保持。客户端清单发布为1.0.7，包位于 `/opt/aurora-updates/windows/1.0.7/Aurora-win-x64.exe`；脚本确认网关业务二进制、既有Nginx配置和网关数据摘要保持。没有调整账号、额度、模型配置或80/443配置。

- 网关备份：`/var/backups/aurora-gateway/aurora-gateway-upload-streaming-20261014-cf75452`；上一版为 `aurora-gateway-upload-model-routing-20261014-b08e284`。
- 客户端备份：`/var/backups/aurora-updates/aurora-client-update-1-0-7-streaming-20261014`；更新包保留1.0.6和1.0.7。
- 两个部署入口自动清理更早构建成功；本任务四个上传目录/压缩包随后已清理。受保护备份保留，回退不应用旧账本覆盖真实新增用量。

按最新[服务器流程](server-release-workflow.md#5-推送完成与本机保持)，以部署成功回执为完成依据，未额外回读清单、下载服务器完整包或发起收费模型采样。本机实际运行文件仍1.0.5，SHA-256保持 `6be0112db995648299217fbcc5b72d6044896b6d5e01fa02511dd3562939d95b`，原PID11088保持；备用app/exe文件仍1.0.2且摘要保持。没有替换、安装、终止或重启本机现用程序，也没有代点更新。用户自行通过「更多功能→更新」安装1.0.7；真实安装及更新后的实际任务使用待用户验收，无需回传确认。

发布解耦复查通过：本次仅递增版本和执行已验证的独立包发布；客户端、网关、原配置/数据及本机安装边界保持。候选包与回执保留，任务构建缓存和源码worktree在保存交接后清理。
