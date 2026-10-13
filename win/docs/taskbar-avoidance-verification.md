# 系统任务栏避让 · 2026-10-13

系统底部任务栏弹出时，Aurora 输入条和软件底栏按相同距离向上移动，底栏图标与命中层同步；任务栏收起后恢复原始位置。最低受管窗口与任务栏之间留出 12 个 WPF 逻辑像素。常驻任务栏已被启动工作区避开时不重复上移。

原实现只在 App 启动时读取 `SystemParameters.WorkArea`。自动隐藏任务栏出现不更新这份启动快照，因此两者保持原位。探针先忽略任务栏边界，复现两个真实 HWND 与注入任务栏区域相交，再启用相同生产避让路径验证移动和恢复。

## 边界与设计

- `WindowsTaskbar.cs` 只读枚举 `Shell_TrayWnd` / `Shell_SecondaryTrayWnd`，将原生边界裁到对应显示器；隐藏激活条、侧边任务栏和不相交显示器不触发底部避让。[GetWindowRect](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowrect) 返回屏幕坐标；程序已有 PerMonitor DPI 声明，适配器与原生窗口使用同一物理坐标系。
- `DesktopLayer.Taskbar.cs` 拥有原始锚点、临时偏移和 80ms DispatcherTimer。仅移动原生容器，使用 NOSIZE/NOZORDER/NOACTIVATE；不改变子 HWND 大小、窗口裁剪、焦点、透明合成或聊天开合计时器。[SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos) 的这些标志限定了移动范围。
- App 显式登记输入条，DockHost 显式登记两层底栏；普通组件保持原定位。底栏布局只读 `LayoutBounds` 原始锚点，重绘不把临时上移写回布局。其他布局/图标消费者继续读 `VisibleBounds` 的实际显示位置。
- 最后一个受管窗口关闭时停止计时器并解除 Tick；底栏关闭/重建不影响仍存在的输入条监听。读取失败保留已知位置和诊断，后续成功读回恢复；逐窗口移动成功后才记录已应用偏移，失败可以重试。
- 采用现有深色紧凑界面、原系统字体、间距和品牌图形，只调整安全边界，不增加产品按钮或提示。iOS HIG / WidgetKit 仅应用内容优先和安全区域原则，avoid-ai-design 按现有组件范围复查，没有引入通用卡片、渐变或装饰。

## 验证

从已提交 Windows 基线构建独立副本，仅合入本次六个源码文件及 App 三处窄接入。其他正在进行的恢复、桌面创作、任务续跑源码未编入交付包；共享工作区的当前组合也已构建成功。

| 检查 | 结果 |
| --- | --- |
| Release 独立发布 | 通过 |
| `--taskbar-smoke` | 24 项通过：遮挡复现、同步位移、底栏两层对齐、原生尺寸不变、展开下沿固定、重绘/重建、读取失败保持、恢复、连续切换无漂移、其他组件/显示器不受影响、关闭清理 |
| 真实任务栏适配 | 200% DPI，实际边界 x=0/y=1904/3200×96；输入条 bottom=1864，底栏 bottom=1880，两者不相交，底栏间距24物理像素 |
| 聊天 `--message-smoke` | 通过；视口/开合/输入/滚动/动画/取消回归及逐帧原生检查 |
| `--message-close-smoke` | 活动动画关闭和清理通过 |
| `--dock-icon-smoke` | 底栏真实图标/透明合成回归通过 |
| 自包含单文件版 | 同一 24 项任务栏检查通过 |
| 视觉 | 已查看真实 WPF 内容与 HWND 坐标合成的紧凑/展开预览，间距和内容层级保持；合成图中的灰条为注入任务栏，不是桌面截图 |

证据保存于 `artifacts/evidence/taskbar-avoidance/final/`。`taskbar/taskbar-checks.json` 包含检查、坐标、真实 Shell 读回；PNG 为注入边界的合成预览。真实系统自动隐藏的整段出现/收起动画未逐帧录像，多台设备及其他 Windows 版本未验收。

本机完整 `artifacts/app` 的 13 个发布文件和 `artifacts/exe/Aurora.exe` 已更新，摘要与验证候选一致；旧 PID 21964 正常关闭，新 PID 23340 运行，现有持久配置/账号/聊天/偏好字节保持。部署后真实任务栏处于隐藏激活条状态，输入条和底栏回到原锚点，底栏两层坐标一致。`deployment.json` 包含进程、文件摘要和读取坐标（PowerShell 进程坐标受系统 DPI 虚拟化，不与探针物理坐标混用）。

解耦复查：**通过**，范围为 App→DesktopLayer/WindowsTaskbar、DockHost→DesktopLayer 及聊天 Reveal 调用链。检查实际 diff 和调用者，偏移/监听生命周期全部归显示层；未改变 Core、规划器、工具、HTTP 契约、持久配置或恢复日志。外部几何读取可通过构造器注入，失败与关闭路径均有原生验证。Explorer 容器及主屏布局为原有依赖，自动重挂载 Explorer 不在本次范围。

复验（在 `win/` 目录；构建和数据目录使用本任务独立路径）：

```powershell
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <独立构建目录> -o <独立程序目录>
<独立程序目录>/Aurora.exe --taskbar-smoke <独立验收目录>
<独立程序目录>/Aurora.exe --message-smoke <独立聊天验收目录>
```
