## 配套发布进展（2026-10-14）

上述候选及未部署说明是2026-10-13的历史记录。现已发布1.0.4配套网关/客户端，真实供应商风格澄清和明确风格后工具规划、完整服务器下载均通过；本机保留1.0.2。完整实桌整理仍待补充生产账号额度并手动更新验收，详见[配套发布验证](desktop-organization-release-verification.md)。

# 整理桌面默认流程

2026-10-13，Windows范围。整桌整理先询问风格；已明确风格或本次风格回复直接承接。没有附加要求时：选择符合风格的真实壁纸或程序绘制壁纸、最近使用的最多8个软件底栏、隐藏图标、参考明确偏好与使用线索创建2–3个离线实用组件、任务栏自动隐藏。用户保留/排除要求优先，单项图标排列或换壁纸不触发整套流程。结束汇报实际系统和组件结果；不足8个、未接入、失败、拒绝、取消和未知均如实显示。

## 入口与运行

- 规则：`src/Aurora.Gateway/Prompts/execution.md`、`GatewayPrompt.cs`；风格和习惯判断由模型消费当前请求/对话/明确记忆完成，不在本机用关键词猜用户风格。
- 可选`desktop_organization_available`能力独立于壁纸/浏览器/视觉；Protocol的`OrganizationToolCatalog.cs`提供`read_recent_apps`、`pin_recent_apps`、`read_taskbar_state`、`set_taskbar_autohide`。未声明的新工具不下发，旧字段/客户端保持兼容。
- Windows适配：`RecentApplications.cs`只读当前账号UserAssist v5记录的真实启动时间，ROT13和KnownFolder解析后只接受仍存在的本机exe/指向exe的lnk，同一exe去重、最新优先。模型得到ID/名称/时间，路径只在本机按次确认里展示。未知记录版本、记录关闭和不能解析的商店应用跳过；当前记录并非所有软件的完整使用习惯，不捏造或凑数。
- `DesktopOrganizationTools.cs`拥有请求内候选；`DockEntries`保存recent-身份，仍支持原desktop-和系统入口。固定操作经`DesktopLookService`发布/保存/读回，失败恢复旧名单及入口。下一模型轮刷新外观/合法ID，避免旧快照覆盖新底栏。请求结束清候选，不启动任何软件、不移动桌面文件。
- `TaskbarSettings.cs`使用Shell的自动隐藏设置和读回，保留其他位；失败/取消尝试恢复原状态，恢复失败明确报告。独立注册`taskbar:autohide`恢复目标，不改只读`WindowsTaskbar`避让监听。接口依据[ABM_SETSTATE](https://learn.microsoft.com/en-us/windows/win32/shell/abm-setstate)与[SHGetKnownFolderPath](https://learn.microsoft.com/en-us/windows/win32/api/shlobj_core/nf-shlobj_core-shgetknownfolderpath)。
- `ToolOutcomeSummary`只从实际工具结果形成读回摘要，`GatewayPlanner`提供只读汇报；MainWindow聊天记录合并该摘要及Controller实际结果，后续失败/取消保留已执行的系统结果。组件仍整批预检和原有撤销，系统工具不假称可撤销。中断任务栏必须读回任务栏，中断底栏必须重新读取底栏/近期候选，不用无关文件观测解除状态。

## 验证与保留项

Core137、原生工具70、AgentLoop84、网关422项通过；网关供应商为替换HTTP，并非真实DeepSeek。Release客户端编译0警告/0错误。Windows独立探针覆盖真实UserAssist读取（当前8个）、近期排序/去重、请求候选清理、底栏实际保存与重载、拒绝与失败恢复、真实任务栏设置/读回/恢复、取消、WPF风格问题和工具+组件最终汇报。实际PNG已检查：系统字体、克制的浅深层级，结果正文可滚动；风格问题仅保留必要一句，组件界面沿用已有标题/功能规范。

WPF风格问题和汇报测试使用替换规划器（报告里的壁纸/任务栏文案为该UI测试的证据夹具），没有把UI测试文案当作真实供应商端到端完成。测试没有修改用户组件、底栏或持久图标，任务栏原设置已经恢复。未替换现用客户端、未部署生产；完整候选位于`artifacts/desktop-organization/app/`与`gateway/`，需客户端/网关配套更新。真实模型的多轮风格澄清、完整自主选壁纸/习惯组件和实桌排列仍待配套版本部署后的用户验收。

证据保存在`artifacts/desktop-organization/evidence/`（不提交）：checks/results JSON、实际汇报PNG及main提交后验证日志。探针和测试账户/数据使用独立目录；私人软件名称没有导出到证据，只记录数量。候选不混入活动聊天转速或生产兼容排查任务的未提交源码。

## 解耦复查

通过（本次整理调用链），有上述数据覆盖和真实模型验收保留项。Core仅增合法opaque ID格式及IPlanner只读结果契约，无Windows/HTTP依赖；Tools只依赖Protocol和可替换整理适配器，不读Core状态/WPF/账号；Windows组合层经既有外观事务连接底栏，近期记录不进入用户记忆文件。系统设置和候选由适配器拥有，聊天显示不执行系统操作。检查最终diff、直接调用方、重启加载、失败恢复、任务恢复观测、取消/请求结束和关闭清理；功能测试与结构结论分开记录。

## 复验

从win运行：

```powershell
dotnet run --project tests/ClearDesk.Checks -c Release
dotnet run --project tests/Aurora.ToolChecks -c Release -- C:/Temp/aurora-organization-tools
dotnet run --project tests/Aurora.AgentLoopChecks -c Release -- C:/Temp/aurora-organization-loop
dotnet run --project tests/ClearDesk.GatewayChecks -c Release -- C:/Temp/aurora-organization-gateway
artifacts/desktop-organization/app/Aurora.exe --desktop-organization-smoke C:/Temp/aurora-organization-desktop
```

最后命令真实短暂切换任务栏自动隐藏并在finally恢复；底栏/组件仅修改测试自己的配置。探针不启动软件、不更换用户壁纸、不隐藏用户图标。
