# 问候回复与聊天文字选择（2026-10-13）

用户实际截图中，“早上好aurora”被扩成桌面组件/底栏清单和新任务邀请。最新更正要求聊天文字可选中，不是增加文字回复功能。范围只涉及 Windows。

## 当前结果

- `GatewayPrompt.System`要求只回应当前请求：问候/感谢/闲聊不汇报桌面、不推荐或追问任务、不调用工具；用户明确要求建议或操作时保留相应能力。“早上好aurora”与带空格版本只回复“早上好，指挥官。”。已经答复的普通对话返回`task_complete=true`，不留下待继续的任务。
- 历史正文用单向绑定的只读WPF TextBox显示，保持原14号正文/21行高、11号角色、深灰底色及消息间距。支持部分选择、全选、Ctrl+C和右键复制；不可编辑、剪切或粘贴。鼠标滚轮由整份记录滚动。
- 客户端完整候选在`artifacts/chat-restraint-selection/app/`，Linux网关候选在`gateway/`，证据在`evidence/`。本任务未替换正式运行客户端、未部署服务；生产发布由workbook登记的统一发布任务占用。独立候选不包含随后另一个聊天的桌面打字动效改动。

## 验证

- 修改前，实际窗口探针失败于“聊天正文不能选中或不是只读文字”；网关供应商输入契约检查失败于缺少简短问候与不主动推荐任务的政策。
- 修改后，356项网关回归通过（替换供应商，不能当作真实模型回复证据）。30项持续任务检查通过。
- 用实际GatewayEngine导出无凭据的供应商请求，带真实相同的工具目录与桌面/底栏fixture；服务端读取已配置的供应商Key直接调用Flash，不修改服务/配置/生产账本，不传回Key。最终light/pro各7种原话，共14个真实供应商样本全部通过：问候、旧任务历史下的问候、感谢、闲聊、常识问答、明确新增时钟、用户明确要求一个建议。4个问候均精确为“早上好，指挥官。”，普通对话无工具/动作且已答复状态为完成；两档明确请求均输出一个时钟动作，未实际执行该模型操作。建议只在明确要求时给出，没有追加操作邀请。
- 初次真实样本揭示light问候/感谢等被标为未完成，以及建议末尾仍有邀请；据此补充完成状态和最终回复自查后重跑14项。初次pro明确请求耗尽思考输出额度被截断；最终同原话返回有效时钟计划。模型具有采样性，14例不证明所有未来原话永远没有扩展回复。
- 实际桌面窗口通过正文部分选择、原生命令复制/全选、剪切/粘贴禁用、滚轮、长文换行/滚动/保留阅读位置、96帧实际裁剪、开合/快速反向、输入/思考/取消/关闭检查。`text-selected.png`已目视检查灰蓝选中高亮；`input-smoke.json`、`message-close.json`、`quit-motion.json`均passed。旧探针改为只统计可见的可编辑输入，避免把新增只读正文与原有隐藏恢复按钮当作额外输入控件。
- 隔离Release客户端和linux-x64网关发布成功。未改变恢复内核或其封存校验。

## 解耦复查

通过，检查范围为Engine→GatewayPrompt→Protocol验证、MainWindow的消息绑定/滚轮/开合与关闭清理，以及ChatHistoryStore和GatewayPlanner的直接调用链。System政策由网关拥有，不在WPF按关键词伪造问候；客户端仍预检动作。只读正文仅持有显示选区，`Mode=OneWay`不写消息或持久上下文，复制使用系统命令。滚轮事件明确发往同一MainWindow的HistoryScroll，无新全局状态、外部依赖、定时器或生命周期订阅；CloseChatHistory继续移除ItemsSource/清空显示集合。不改Core、聊天存储格式、任务存储格式或旧客户端动作契约。

## 复验入口

在`win/`运行，所有路径应指向新的独立目录：

```powershell
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <cache>/gateway-build -- <cache>/gateway-check
rtk proxy dotnet run --project tests/Aurora.AgentLoopChecks -c Release --artifacts-path <cache>/loop-build -- <cache>/loop-check
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <cache>/export-build -- --export-chat-requests <cache>/provider-requests
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <cache>/export-build -- --verify-chat-replies artifacts/chat-restraint-selection/evidence/model-results.json
rtk proxy powershell -NoProfile -Command "Start-Process artifacts/chat-restraint-selection/app/Aurora.exe -ArgumentList '--message-smoke','<cache>/ui' -WindowStyle Hidden -Wait"
```

`--export-chat-requests`仅导出fixture请求，不调用真实供应商；`--verify-chat-replies`验证已有样本。重新评估真实模型应经授权的供应商环境发送导出的请求，只保存final plan及usage，不保存Key或思考内容。UI探针复制测试临时使用系统剪贴板并恢复原内容，聊天/组件数据均写独立目录。

正式启用需发布配套网关和完整客户端包，并重新启动客户端；不能只替换Aurora.dll。运行入口及现有部署流程继续见RUNBOOK和gateway-runbook。已有其他任务的源码/文档/发布产物保留。
