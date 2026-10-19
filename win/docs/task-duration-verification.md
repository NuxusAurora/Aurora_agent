# 每次任务总耗时（2.0.24，2026-10-18）

Light 和 Pro 在任务结果下显示「耗时 5分03秒」。不足一分钟显示秒，超过一小时显示小时/分/秒；按实际毫秒向下取整。历史记录保存可选 `DurationMilliseconds`，重启后恢复，旧记录和用户消息不补造耗时。

从本次请求开始，到产生最终结果计时，包含模型处理、工具执行及审批等待；运行中补充要求导致的内部取消继续沿用原起点，新任务重新计时。停止或失败的结果也显示已消耗时间。暂停后手动继续属于新的执行段，不累计离线/空闲时间。

源码：`RequestDuration.cs` 使用请求所属的单调 `TimeProvider`；`ConversationSession` 和 `MainWindow.xaml.cs` 分别拥有 Pro / Light 生命周期；`ChatHistoryStore.cs` 只存毫秒元数据并格式化；`MainWindow.xaml` 只绑定次要文字。回复原文和模型上下文不拼接耗时，不改网关、账号、工具审批和封存恢复内核。

验证入口：

```powershell
rtk proxy dotnet run --project win/tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj --artifacts-path <独立构建目录> -- <全新测试目录>
rtk proxy powershell -NoProfile -File win/scripts/validate-task-duration-candidate.ps1 -Executable <Aurora.exe> -EvidenceDirectory <独立证据目录>
```

专项候选执行 `--task-duration-smoke`、`--project-smoke`、`--connection-smoke`。计时探针用可控时钟走真实请求与 WPF 模板，不调用真实模型或操作用户文件。输出 Light / Pro / 窄 Pro 截图与 `checks.json`。

当前验证：225项任务循环检查通过，覆盖格式临界、旧记录兼容、持久化、模型与执行合计、新任务归零、失败、显式取消、补充要求连续计时及独立时钟。开发构建0警告/0错误；实际WPF专项、项目与连接验收通过。已目检Light及窄Pro截图，复用现有字体/颜色，结果下方独立次要行无遮挡，不新增卡片、装饰或说明文案。

解耦复查：通过，范围为请求→只读历史元数据→WPF模板及直接调用方。时钟由每次请求持有，补充要求仅显式传递同一计时对象，没有全局计时状态、额外计时器/事件订阅或反向Core依赖；计时对象随异步调用释放。原有取消、服务释放、会话切换与持久化失败路径保持，测试验证回复文本不含耗时。

正式main候选、单文件验证及本机安装回执待本轮交付后补入本节。
