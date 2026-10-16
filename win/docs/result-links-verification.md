# 结果链接（2026-10-15）

## 行为与入口

Windows 2.0.8 的 Light/Pro 聊天记录支持 Markdown 文件/网址链接、直接网址，以及反引号内的 Windows 绝对路径。含空格的路径使用 `[文件名](<C:/完整路径>)`。链接以可选择、可复制的文字呈现，左键无需按 Ctrl 即可打开。本地文件交给系统关联程序；网页进入 Aurora 独立浏览器。

网页右键菜单按用户参考图提供「在以下位置打开」分组、新标签页、新窗口、默认浏览器、复制链接及链接另存为；本地文件提供打开、打开所在文件夹、复制链接及另存为。菜单采用既有深色基调、线性图标、悬停和键盘焦点反馈。目录不提供文件另存为。原聊天文字选择、复制、全选和滚轮行为保留。

`GatewayPlanner.ResultLinkPresentationPreference` 在每轮请求中要求必要的成果/来源直接给出链接，并要求真实文件或实际返回的网址，不编造路径。此次不修改服务器提示、生成工具、对话存储格式或长期记忆；真实供应商的自然语言遵循未采样。

## 源码与复验

- `ResultLinks.cs`：无副作用的目标/文字识别，仅允许 HTTP(S) 和本地盘符文件；拒绝带凭据网址、UNC、相对路径及脚本/系统协议。代码围栏保持普通文字。
- `ResultMessageView.cs` / `ResultLinkStyles.xaml`：替换历史正文的纯 TextBox，真实用户点击才打开、复制或保存；下载/复制写独立临时文件，成功后替换用户选择的目标，失败/取消清理临时文件并保留原目标。关闭原窗口会取消保存，晚到失败不重开提示。
- `ResultLinkBrowser.cs`：独立用户浏览器及标签生命周期；使用独立 `result-browser-profile`，不与模型工具浏览器共享配置，也不接宿主账号、工具或 WebMessage/HostObject 桥；禁止网页启动外部协议或转到本地文件，关闭清理 WebView。网页权限默认拒绝、禁用密码自动保存和表单自动填充。
- HTTP「链接另存为」保存当前目标的 HTTP 响应，不携带客户端或网页会话凭据；需要网页登录的下载可在已打开网页内使用其下载入口。外部浏览器和系统文件关联由 Windows 配置决定。

```powershell
rtk proxy powershell -NoProfile -File win/scripts/publish.ps1 -OutputDirectory <独立候选目录>
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <候选目录> -ValidationScript win/scripts/validate-result-links-candidate.ps1
rtk dotnet run --project win/tests/Aurora.AgentLoopChecks -c Release --artifacts-path <隔离构建目录> -- <隔离数据目录>
```

`--result-links-smoke <隔离目录>` 检查实际 WPF 链接、菜单动作分派、真实剪贴板、真实文件复制/回环 HTTP 下载、失败与取消保留目标、真实 WebView 内容、多标签/新窗口、网页到本地导航拒绝、初始化关闭竞态，以及 Light/Pro 历史重载后呈现及原文不变。外部浏览器和系统关联程序不由探针真实启动；已检查传递目标与操作分派。

## 验证与交付

开发 Release 零警告/错误；45项链接专项检查及138项 AgentLoop 检查通过；聊天选择、复制、只读、滚动及开合回归通过。实际查看独立正文、深色右键菜单及 Light/Pro 历史渲染图。

实际 main 源码提交 `61103ec10d9db89cab7b21aaf5d3758436ef9d63` 从干净副本发布，正式候选的原生工具、连接、聊天及45项链接专项验收全部通过；同一提交的138项 AgentLoop 检查通过，源码已正常推送。候选为 `artifacts/result-links/candidate-61103ec/`，与产物摘要绑定的批准为该目录 `validated.json`；验收图和详细检查位于其引用的 `evidence/d19db5d5db3d4111a7810183161229f8/`。解耦结论与功能测试分别见本页对应章节。

复用该候选安装至 `%LOCALAPPDATA%/Programs/Aurora/Aurora.exe`，版本 `2.0.8+61103ec`，正式 PID 43364，安装后及独立复查均响应且有窗口。载荷 SHA-256 为 `99A3CA3E8F552590775DDCF7F7B3F7EBB657BBACDA9FC4D90211EE4CC68909E2`。正常退出旧版、完整受限 ACL 程序/数据备份及替换前后数据摘要检查通过，备份首次成功；安装约81.87秒。备份根为 `%LOCALAPPDATA%/AuroraDeploymentBackups/client-install-22783e2c898a48a690d7730e5a0d4256/`，保留全部既有备份。安装回执为 `artifacts/result-links/local-install/local-install.json`，交付目录为 `artifacts/result-links/delivery-61103ec/`。

## 解耦复查

通过，范围为 GatewayPlanner 呈现偏好 → MainWindow 历史模板 → ResultLinks/ResultMessageView → 独立结果浏览器和文件保存。识别只返回不可变目标，不打开文件、不调用网络；用户浏览器与模型 BrowserTools 各自拥有配置和生命周期，无反向引用或新共享业务状态。UI 不改工作文件生成、领域执行或历史原文，保存失败/关闭清理与 WebView 销毁已检查。保留现有 WPF MainWindow 模板绑定和系统文件关联依赖。
