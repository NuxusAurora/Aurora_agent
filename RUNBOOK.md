# 运行说明

程序：清桌，嵌入本机 Windows 11 桌面的 Agent，清爽浅色界面。对话入口、歌词、小猫由本程序原生容器挂载在 Explorer 桌面内；Win+D 后保留，普通软件显示在上方。本机的不可见/黑块问题已经修复，用户确认实际桌面显示和输入正常，详见 [桌面显示修复](docs/desktop-visibility-fix.md)。第一单元范围见 [实施计划](docs/plans/desktop-agent-v01.md)。

## 给使用者

双击项目根目录的 `启动清桌.cmd`。发布程序是 `artifacts/app/ClearDesk.exe`，也可以直接双击它。当前电脑已安装 .NET 10 桌面运行时，并已登录 Codex CLI 0.149.0；无需在本程序填写密钥。

界面只有一个对话输入框。输入一句需求，按 Enter 发送。比如：

- 让歌词变成两份，在边上加一只小猫，打开 Bilibili。
- 只把第二份歌词放大到 28 号，把小猫放到第一份下方。
- 把第一份歌词移到右上角，再改成蓝色。
- 移除小猫。 / 把所有歌词移到右边。
- 撤销刚才的修改。 / 退出清桌。
- 导入 C:\Music\song.lrc。（换成你自己的完整文件路径。）
- 整理桌面图标，清爽一点。 / 图标排在左侧。
- 图标间距再紧凑一些。 / 改成宽松的排列。
- 恢复原来的图标排列。

每份组件是桌面容器内的独立原生子窗口，没有任务栏应用窗口。没有功能按钮、滑块、下拉选择、关闭按钮或拖动入口；位置、字号、颜色、移除与撤销都通过 AI 对话执行。对话面板固定在主屏幕右下方，按 Win+D 即可看到。AI 正在处理时，输入「取消」「停止」或「算了」会立即取消本次请求。输入「退出清桌」关闭本程序及其组件。

网页和软件启动无法通过组件撤销关闭。网页回执表示 Windows 接受了默认浏览器打开请求，不代表网页已经加载成功。软件仅在其注册安装路径或已接入的常用安装位置可用时启动，否则明确报告找不到。

桌面配置保存在 `%LOCALAPPDATA%/ClearDesk/desktop.json`。每条 AI 请求使用同目录 `ai-jobs/<随机ID>/`，请求结束或取消后清理。程序不读取或复制登录凭据，也不修改 Codex 全局配置。每次理解需要联网，使用已有 Codex 账户额度；网络问题会显示失败或最多 3 分钟超时。

## 图标排列

“整理桌面/美化桌面”默认将主屏的 Windows 图标按名称排在右侧，保留均匀留白，避开当前清桌入口和已显示的小组件。也可要求左侧、紧凑或舒展；只改间距时记住此前的方向，重启后仍能读取设置。每次整理先计算全部位置和保存原排列，空间不足时明确拒绝。

原排列及最近成功设置保存在 `%LOCALAPPDATA%/ClearDesk/icon-layout-backup.json`。“恢复图标排列”恢复上一次整理前的位置和相关排列标志；新增图标保持原位，已删除/改名的旧身份略过并计数。备份是单层的，新的成功整理会替换它；“撤销”仍针对清桌组件，撤销图标请明确说“恢复图标排列”。中途失败或取消会尝试回滚本次位置，已有备份保留。

图标操作改变位置和定位所需的自动排列/对齐标志，不移动、删除、重命名文件，不更换图标或壁纸。首次支持主屏；显示器布局变动后暂不恢复旧坐标。当前不支持逐个图标细调、类别分区、图标大小、持续监控新增图标或多屏统一整理。AI 只收到白名单方向/间距摘要，图标名称、身份和坐标留在本机。

## 音乐与当前范围

没有歌曲时，歌词界面自动收起，位置、字号、颜色和份数仍会保存；检测到网易云系统媒体会话中的歌曲后恢复，暂停时保留显示。未检测到会话、歌曲标题为空、媒体关闭或暂时读取失败时收起。收起期间仍可通过对话细调配置；小猫和对话入口照常显示。

输入「导入」加本地 .lrc 文件的完整路径，AI 生成导入动作。执行器只读取本次原话中明确写出的本地绝对路径，拒绝网络路径和其他文件类型；最大 1 MB。无歌曲时导入也不会打开歌词卡片；检测到歌曲后按系统播放时间显示，缺少歌词时提示导入。换歌后清除前一首导入的歌词，避免显示错误内容。LRC 文件不会在重启后自动重载。

已实现：桌面嵌入、Win+D 保留、纯文字对话入口、真实模型的结构化动作、主屏图标左右排列/间距/恢复、0–4 份独立歌词窗口及无曲收起、0–3 只小猫、位置/字号/颜色/移除、对话撤销、明确路径 LRC 导入、对话取消与退出、本地配置、Bilibili 等限定 HTTPS 网站和常用已安装软件启动。提供网易云系统媒体会话适配器及播放/暂停/上下首命令；本机测试时未检测到网易云会话，真实播放兼容性尚待验收。

待实现：网易云歌单和自动歌词获取、四象限真实软件布局与跨应用内容拖拽、通用新组件、伙伴自定义形象、主题/壁纸创作与搜索、语音输入、多显示器布局。当前组件按主屏幕可用区域保存和限制位置。桌面模式不支持全局置顶；旧配置的 Pinned 标志读入时归零。Explorer 桌面容器是 Windows shell 的实现细节，目前只在本机 Windows 11 验收；资源管理器重启后需重新打开程序，自动恢复与其他 Windows 版本待验收。

## 源码入口

| 路径 | 职责 |
| --- | --- |
| src/ClearDesk.Core/Contracts.cs、Actions.cs、DesktopController.cs | 动作、不可变组件记录、只读快照副本、完整计划预检、执行及撤销 |
| src/ClearDesk.Core/PlanSchema.cs、Lyrics.cs | JSON Schema 与 LRC 时间轴 |
| src/ClearDesk.Core/IconGrid.cs | 与平台无关的网格、边界及占用区域避让 |
| src/ClearDesk.Desktop/App.xaml.cs | 平台组合入口、单实例、全局生命周期 |
| src/ClearDesk.Desktop/MainWindow.xaml(.cs) | 唯一对话入口、简短实际回执、取消；内置原生验收路径 |
| src/ClearDesk.Desktop/WidgetWindow.xaml(.cs)、WidgetHost.cs | 独立歌词/猫窗口及音乐显示订阅 |
| src/ClearDesk.Desktop/DesktopLayer.cs、DesktopProbe.cs、NativeProbe.cs | 查找 Explorer；创建自己的原生容器承接现代桌面合成、WPF 挂载及 DPI/圆角；原生位置和生命周期验收 |
| src/ClearDesk.Desktop/CodexPlanner.cs | Codex CLI 推理适配器、受约束 JSON、禁用工具、超时/取消清理 |
| src/ClearDesk.Desktop/StateStore.cs、WindowsActions.cs、MusicSource.cs | 原子存储、限定网站/软件启动、网易云媒体适配 |
| src/ClearDesk.Desktop/MusicVisibilityProbe.cs | 明确启用的模拟音乐源；真实原生窗口的无曲收起、有曲恢复及清理验收 |
| src/ClearDesk.Desktop/ShellDesktopIcons.cs、DesktopIconService.cs | Shell 视图/图标身份、物理坐标、原子备份、恢复及失败回滚；每次操作释放 COM/PIDL |
| src/ClearDesk.Desktop/DesktopIconProbe.cs | 替换 Shell、真实桌面及真实 AI 图标验收；始终恢复原排列 |
| tests/ClearDesk.Checks/Program.cs | 核心边界与失败行为检查 |
| scripts/run.ps1、启动清桌.cmd | 无构建产物时自动发布并启动 |

## 开发与验证

在根目录运行；修改前按 workbook 登记独立缓存及使用的输出位置。下面的 artifacts 位置是约定的本地输出，均不提交 Git。

```powershell
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path artifacts/build -o artifacts/app --nologo
rtk proxy dotnet run --project tests/ClearDesk.Checks/ClearDesk.Checks.csproj --artifacts-path artifacts/checks --nologo
```

真实原生验收会调用 AI、创建测试窗口并实际发送一次 Bilibili 打开请求。使用独立临时目录，测试配置不写入正式配置；测试结束自动退出，结果为 `smoke.json` 或 `error.txt`。

```powershell
$taskSmoke = Join-Path ([IO.Path]::GetTempPath()) ('cleardesk-smoke-' + [Guid]::NewGuid().ToString('N'))
$taskApp = Join-Path (Get-Location) 'artifacts/app/ClearDesk.exe'
$taskProcess = Start-Process -FilePath $taskApp -ArgumentList "--smoke-test `"$taskSmoke`"" -WindowStyle Normal -PassThru
$taskProcess.WaitForExit()
$taskProcess.ExitCode
Get-Content -LiteralPath (Join-Path $taskSmoke 'smoke.json') -Encoding UTF8
```

`main.png` 和各组件 PNG 是运行中实际 WPF 控件的渲染，不是完整桌面截图，也不包含原生容器圆角的裁剪结果。`NativeProbe.cs` 另查原生 HWND、Windows 可见样式与物理窗口矩形；探针也检查容器、alpha=255 重定向和 SoftwareOnly。样式、点命中和离屏渲染均不能独立证明桌面上的实际像素正确显示，需实际桌面观察。

将 `--smoke-test` 换为 `--capture-preview` 可只恢复对应测试目录 `data/desktop.json` 并生成外观预览，避免重复 AI 请求和网站启动。该模式输出 render.json，用 configured_widgets 和 rendered_widgets 分别记录已保存配置数和当前实际显示数；无歌曲时两者可以不同，不证明 AI 执行。

`--host-smoke <独立目录>` 不调用 AI、网页或模拟键盘。通过同一控制器创建两份歌词和小猫，移动第二份并读回真实屏幕位置，删除时确认原生容器已销毁，撤销重新创建，最后清空并确认资源释放；输出 host-smoke.json。测试时使用独立配置，正式实例需先退出，结束后重新打开正式实例。每个组件的层级为 Explorer → ClearDesk.DesktopHost → WPF；现代桌面仅给自己的容器加不透明 alpha 重定向，不修改 Explorer 样式。

`--smoke-test` 和 `--host-smoke` 的歌词显示检查需要网易云媒体会话中已有歌曲，否则明确失败。没有会话时使用 `--music-visibility-smoke <独立目录>`：只在该模式注入模拟音乐状态，核验真实窗口的无曲收起、有曲恢复、暂停保留、隐藏期间细调、布局副本隔离、已删除歌词不恢复、猫不受影响及退出清理，输出 music-visibility.json。它不调用 AI、音乐客户端或键盘，不证明网易云兼容性。正式实例使用真实 MusicSource，不使用模拟源。

`--desktop-smoke <独立目录>` 不调用 AI；创建自己的普通验收窗口，实际发送 Win+D，核验其最小化及桌面组件点命中，并只向本程序已获得原生焦点的输入框发送测试字符，然后再次 Win+D 恢复软件、关闭自己的验收窗口并恢复鼠标位置。输出 desktop-smoke.json。`--close-smoke <独立目录>` 验证请求途中关闭会先等待 AI 取消/清理，再关闭主入口，输出 close-smoke.json。

正式交付证据将保存在 `artifacts/evidence/`，结论与保留项集中记录于 `docs/verification-v01.md`。

图标验收模式均使用独立目录及配置，正式实例先退出，结束后重新打开：`--icons-probe <目录>` 只读真实图标视图；`--icons-service-smoke <目录>` 用替换 Shell 验证备份、重启后恢复、故障/取消及释放，不改真实图标；`--icons-smoke <目录>` 实际整理左右并完整恢复，读回位置及 Shell 标志；`--icons-ai-smoke <目录>` 先设左侧，再通过实际对话入口让真实 AI 改紧凑，确认方向保留，最后恢复最初排列。这些模式不发送键盘，不移动文件。详情及本机适配边界见 [图标整理验证](docs/desktop-icons-verification.md)。

AI 接入采用 [Codex 官方非交互模式](https://learn.chatgpt.com/docs/non-interactive-mode) 的结构化输出；WPF 逐像素透明已关闭，圆角使用原生区域，现代桌面容器采用 [SetLayeredWindowAttributes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setlayeredwindowattributes)。桌面子窗口挂载遵守 [SetParent 的样式与 DPI 约束](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent)。
