# 共享本机工具验证 · 2026-10-12

范围由用户确认：开放电脑操作和Aurora设置，程序更新仍走开发流程；共享本机Codex基本工具，其他API也应能使用。前置契约见[计划](plans/shared-local-tools.md)，运行入口见[RUNBOOK](../RUNBOOK.md)。

## 实现与证据

- CodexPlanner不再忽略用户工具配置，恢复Shell/补丁/进程、图片、网页、浏览器/电脑及已配置插件；保留Luna/low、原生自动审批和进程清理，禁用notify/hooks/子代理。事件检查接受MCP、图片及新增工具，失败或未完成不派发组件动作。
- 本机活动CUA插件的工具被配置为从code mode元数据省略；CLI显式复用运行中app发布的MCP配置并去掉这个展示过滤，不改连接参数、surface权限、插件或全局配置。不能把features开关或工具名称当作服务实际可用的证据。
- GatewayProtocol的调用/结果契约与`ILocalToolRuntime`不包含进程、Windows资源或供应商密钥。GatewayPlanner管理有界调用/回传/取消，GatewayEngine只调用供应商与计量；App注入CodexLocalTools。工具生成文件保存在持续工作区，短期语义记录清理。
- 本轮200项检查通过：88 Core、15 Agent、15 Repair、82 Gateway（含原68与新增14项）。新增覆盖API函数调用→本机结果→最终计划、模型档位/多轮计量、重复/未知ID、失败后禁用后续工具与组件修改、取消、无运行时、旧严格客户端兼容、较长中文结果HTTP传输及持久生成文件。只使用替换供应商，没有声称真实DeepSeek已验证。
- 真实Luna/共享运行时：终端创建文件、apply_patch更新、读回`aurora-shared-tools-verified`；CUA实际执行`await cua.getState()`并识别Chrome extension连接。部分浏览器详细枚举出现`nodeRepl.fetch request failed`，已如实报告。图片生成等恢复的工具已在实际工具元数据发现，本轮没有制造无关图片或执行外部写入验收。
- `--dock-icon-smoke`使用独立数据/互斥量读取网易云真实软件图标，重新configure_dock后图片对象重新生成；实际透明WPF底栏预览已查看，网易云红白原生标记正确，原有纯图标/尺寸/失败样式保持。主输入/聊天用`--message-smoke`回归通过；构建不代替桌面像素验收。
- 证据在`artifacts/evidence/shared-tools/`。正常关闭旧生产PID30184，更新完整正式包并重启38472；已验证持久配置/聊天/偏好字节保持。服务器发布为`aurora-gateway-upload-tools-20261012-a73b`，运行正常且健康provider_configured=false，既有管理网站正六边形/三角标记保留。

## 解耦复查

通过，范围为CodexPlanner/LocalTools/GatewayPlanner/Engine/App和DockIcons/DockHost直接调用链。Core没有引入CLI/WPF/Shell，WindowsActions不接收任意shell；第三方API通过明确运行时接口调用，替换执行器不改供应商HTTP或显示层。模型建议与真实用户原话分开传入并保留原生审批；不派生子代理，不把建议作为新授权。工具结果与调用ID关联，不重放。失败/取消不返回成功计划，剩余批次停止；Dispatcher代次保护不回写已销毁窗口，临时记录清理不删用户生成文件。

保留项：初版共享工具仍依赖本机Codex安装/登录；每个工具任务会使用其Luna工具运行时，所以第三方API的模型费用与本机Codex工具运行时用量是不同来源。原生桌面surface当前未由Codex开放，保持相同策略；浏览器部分连接错误仍需诊断。没有真实供应商密钥，外部推理和其工具调用格式只能先验证替换HTTP。期间另一任务提交了管理网站标记，Linux候选包含该已提交版本，未覆盖其代码。

供应商函数调用格式依据[DeepSeek Tool Calls](https://api-docs.deepseek.com/guides/tool_calls/)；本机CLI配置和插件复用依据[CLI参数](https://learn.chatgpt.com/docs/cli/reference)及[MCP配置](https://learn.chatgpt.com/docs/extend/mcp)。

## 验证入口

`rtk proxy dotnet run --project tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj -- <独立目录>`；加`--tools-real <独立目录>`调用真实Luna并只在验收工作区写文件/查询浏览器。`rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -- <独立目录>`用替换供应商测试共享回路。`Aurora.exe --dock-icon-smoke <独立目录>`允许生产实例继续运行，不启动软件或修改桌面文件；依赖本机实际安装网易云，输出dock-icons.json/dock.png。
