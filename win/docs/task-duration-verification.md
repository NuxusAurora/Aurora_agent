# 每次任务统计：耗时与Token（2026-10-18）

Light 和 Pro 在任务结果下显示「耗时 5分03秒」。不足一分钟显示秒，超过一小时显示小时/分/秒；按实际毫秒向下取整。历史记录保存可选 `DurationMilliseconds`，重启后恢复，旧记录和用户消息不补造耗时。

2.0.25在同一行增加实际Token用量，例如「耗时 5分03秒 · Token 12,345」。合计本次执行全部网关模型轮次（含工具后的续轮和纠错轮），使用网关回执中的`UsedTokens`，不使用账号累计余额差值或字数估算。内部补充要求合计原执行段和调整段，新提交/暂停后手动继续重新计数。中断导致部分轮次缺少回执时显示「Token 已知 123」；没有收到任何用量时显示「Token 未返回」。明确的0显示0；旧记录缺少该字段则保持原显示。

`GatewayPlanner.LastRequestTokenUsage`聚合本轮回执并标记是否完整，经Core的`IPlanner`只读契约输出不可变`RequestTokenUsage`。会话层仅合并内部补充段，`ChatMessage.TokenUsage`作为可选元数据保存；模板只绑定`StatisticsText`，不改变回复原文、模型上下文或账号扣费逻辑。Windows网关业务、Mac与封存恢复内核无变更。

从本次请求开始，到产生最终结果计时，包含模型处理、工具执行及审批等待；运行中补充要求导致的内部取消继续沿用原起点，新任务重新计时。停止或失败的结果也显示已消耗时间。暂停后手动继续属于新的执行段，不累计离线/空闲时间。

源码：`RequestDuration.cs` 使用请求所属的单调 `TimeProvider`；`ConversationSession` 和 `MainWindow.xaml.cs` 分别拥有 Pro / Light 生命周期；`ChatHistoryStore.cs` 只存毫秒元数据并格式化；`MainWindow.xaml` 只绑定次要文字。回复原文和模型上下文不拼接耗时，不改网关、账号、工具审批和封存恢复内核。

验证入口：

```powershell
rtk proxy dotnet run --project win/tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj --artifacts-path <独立构建目录> -- <全新测试目录>
rtk proxy powershell -NoProfile -File win/scripts/validate-task-duration-candidate.ps1 -Executable <Aurora.exe> -EvidenceDirectory <独立证据目录>
```

专项候选执行 `--task-duration-smoke`、`--project-smoke`、`--connection-smoke`。计时探针用可控时钟走真实请求与 WPF 模板，不调用真实模型或操作用户文件。输出 Light / Pro / 窄 Pro 截图与 `checks.json`。

耗时首版验证：225项任务循环检查通过，覆盖格式临界、旧记录兼容、持久化、模型与执行合计、新任务归零、失败、显式取消、补充要求连续计时及独立时钟。开发构建0警告/0错误；实际WPF专项、项目与连接验收通过。已目检Light及窄Pro截图，复用现有字体/颜色，结果下方独立次要行无遮挡，不新增卡片、装饰或说明文案。

解耦复查：通过，范围为请求→只读历史元数据→WPF模板及直接调用方。时钟由每次请求持有，补充要求仅显式传递同一计时对象，没有全局计时状态、额外计时器/事件订阅或反向Core依赖；计时对象随异步调用释放。原有取消、服务释放、会话切换与持久化失败路径保持，测试验证回复文本不含耗时。

正式交付：源码 `a076c08` 排队快进并入main后复验225项通过；从该提交的干净独立worktree构建 `candidate-a076c08`，最终自包含单文件通过耗时9项、项目66项、连接54项。候选SHA-256为 `79FB78AEE020D216546C2B158793A184BA8F8BD81559247FB7BF099633397590`；候选/批准/同文件交付和证据均在 `artifacts/task-duration/`，汇总为 `evidence/summary.json`。

通过既有安装脚本更新正式 `C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，版本 `2.0.24+a076c08`、PID38584，安装回执确认程序摘要一致、窗口可见且有响应、替换后启动前用户数据摘要不变。程序和数据完整备份一次通过；在同一安装锁内校验后保留最近两份完整备份 `cfc006ec1e654c5bb5dced548329848c` / `e04bc3f3e05642359bcec51193adae77`，删除更旧的一份已完成备份。回执为 `evidence/install/local-install.json` 和 `backup-retention.json`。本轮未发布服务器；任务源码worktree及临时缓存按生命周期回收，持久候选与证据保留。

## Token用量验证（2.0.25）

开发逻辑238项通过，新增覆盖JSON和流式多轮回执、纠错轮累计、新任务归零、已知部分/未返回/真实0、内部补充合并、回复原文及持久化兼容。开发构建0警告/0错误，实际WPF耗时与Token合并行、项目66项及连接54项通过；Light/窄Pro截图已目检。

解耦复查通过，限Core只读用量契约→GatewayPlanner聚合→Light/Pro请求结果→历史/模板直接链。账本、网关接口和工具执行不读取UI元数据；没有Core到Desktop的反向引用、全局共享计数、额外订阅或资源。缺少回执仅影响完整性标记，不推测扣费值，取消/失败后已收到值仍可保存。

正式交付：`32ffe46`排队快进并入main后复验238项；干净源码worktree发布的2.0.25单文件通过统计9/项目66/连接54项。候选SHA-256为`5BFE4E0F1A0CCC9BCC1751D276CB1EE62092AC58DDC93DA1EAD95C56D7DBFE50`，同文件批准/交付位于`artifacts/task-duration/candidate-2.0.25` / `delivery-2.0.25`；汇总`evidence/summary-token.json`。

已用既有安装脚本更新正式路径并启动`2.0.25+32ffe46`、PID32500；安装回执确认摘要一致、窗口可见且有响应、替换后启动前数据摘要不变，完整备份一次通过，最近两份完整安装备份经核验保留。回执集中在`evidence/install-2.0.25/`。源码和交付交接已在用户随后授权重试时正常推送至origin/main（5a944c1）。自身源码worktree和临时缓存回收，持久候选/证据保留；后续服务器发布见下节。

## 2.0.25服务器交付（2026-10-18）

复用已验证`32ffe46`同一单文件，未重复编译客户端，服务器公开版本由2.0.23前进至2.0.25。完整包248989231字节、摘要与上述候选一致。以服务器实际SHA-256匹配的2.0.23载荷生成758302字节差分（0.30%），重建后完整摘要一致。新增发布验收通过基础客户端、59项差分/完整回退、更新菜单与快捷更新检查；同一未修改Inno定义生成的Setup通过40项独立身份安装、升级、重装、卸载及六类模拟数据保留检查。

官网Setup为`Aurora-Setup-2.0.25-win-x64.exe`，299769788字节，SHA-256 `169955ebd0e579581e71834d21186ae7c7e2813586535f6323e49a1c3f8bb44e`。封装工具及内含WebView2离线运行时已核对有效签名；仅临时安装封装编译器并已正常卸载，未对现用客户端执行安装。

固定入口`/usr/local/sbin/aurora-deploy-windows`退出0，检查完整包/差分/清单、健康及网关业务/账号数据/无关Nginx摘要保持，原子发布新清单并按保留策略保留2.0.23/2.0.25、清理2.0.10。受保护回执位于`/var/backups/aurora-updates/aurora-client-update-2-0-25-stats-01a152d0`。

同一发布锁内另校验并原子安装对应官网Setup，复用现有动态下载映射；门户源码和PID保持，ready=200、匿名下载401，未重启门户或改变账号权限。官网入口为`https://nuxusaurora.cn/downloads/aurora/windows`，公开版本入口为`https://nuxusaurora.cn/updates/windows/latest.json`。成功依据两个部署命令回执，未额外下载完整生产包或代点客户端更新。

持久包及证据集中在`artifacts/client-updates/2-0-25-stats-01a152d0/`：`evidence/publication.json`、`release-receipt.log`、`installer-deploy.log`、`upload-cleanup.json`和`local-after.json`。两个临时上传目录确认无进程引用后清理，正式完整包/Setup摘要和服务PID保持；本机三个程序基线及现用进程保持。解耦复查通过，限现有打包/固定发布/Setup文件映射直接链，未修改客户端、网关业务、Mac或封存恢复源码；普通用户的生产账号下载/旧版安装仍由其主动触发。
