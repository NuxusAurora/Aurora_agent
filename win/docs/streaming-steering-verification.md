# 流式当前动作与插话调整（2026-10-14）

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

## 1.0.7 客户端与网关发布准备

用户已要求发布服务器、本机保持旧版并自行点击更新验收。服务器客户端基线为1.0.6；本机运行1.0.5/PID11088，app/exe备用路径仍1.0.2。本次递增1.0.7，继承main 76bdede已验证的流式、插话及一键批准；候选与发布证据独立保存到 `win/artifacts/client-updates/1-0-7-streaming-20261014/`。网关需另行部署完整Linux x64包并保留双协议、配置和用户数据；准备记录不表示已发布。
