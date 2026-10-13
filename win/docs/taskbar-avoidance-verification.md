# 系统任务栏避让 · 2026-10-13

系统底部任务栏弹出时，Aurora 输入条和软件底栏共用 260ms 缓入缓出进度上移，底栏图标与命中层同步；任务栏收起后平滑恢复原始位置。快速反向从当前显示位置衔接，系统关闭动画时直接采用最终位置。最低受管窗口与任务栏之间留出 12 个 WPF 逻辑像素。常驻任务栏已被启动工作区避开时不重复上移。

原实现只在 App 启动时读取 `SystemParameters.WorkArea`。自动隐藏任务栏出现不更新这份启动快照，因此两者保持原位。探针先忽略任务栏边界，复现两个真实 HWND 与注入任务栏区域相交，再启用相同生产避让路径验证移动和恢复。

## 边界与设计

- `WindowsTaskbar.cs` 只读枚举 `Shell_TrayWnd` / `Shell_SecondaryTrayWnd`，将原生边界裁到对应显示器；隐藏激活条、侧边任务栏和不相交显示器不触发底部避让。[GetWindowRect](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowrect) 返回屏幕坐标；程序已有 PerMonitor DPI 声明，适配器与原生窗口使用同一物理坐标系。
- `DesktopLayer.Taskbar.cs` 拥有原始锚点、当前/目标偏移、80ms 读取计时器和独立约60Hz帧计时器。共享单调时钟与余弦缓入缓出，目标未变不重启动画。每帧用 [DeferWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-deferwindowpos) / [EndDeferWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enddeferwindowpos) 一起提交同一 Explorer 父窗口下的三个容器，只使用 NOSIZE/NOZORDER/NOACTIVATE；不改变子 HWND 大小、窗口裁剪、焦点、透明合成或聊天开合计时器。
- App 显式登记输入条，DockHost 显式登记两层底栏；普通组件保持原定位。底栏布局只读 `LayoutBounds` 原始锚点，重绘不把临时上移写回布局。其他布局/图标消费者继续读 `VisibleBounds` 的实际显示位置。
- `Place` 始终使用当前显示偏移，新建/重绘底栏不跳到目标；`LayoutBounds` 仍还原锚点。动画完成即停止帧计时器，最后一个受管窗口关闭同时停止监听与动画并解除 Tick；底栏关闭/重建不影响仍存在的输入条监听。读取失败保留已知目标和诊断；原生移动失败停止动画，后续读取可从最后成功帧重试。批次成功后才记录偏移，Defer失败不再次结束已释放批次。
- 采用现有深色紧凑界面、原系统字体、间距和品牌图形，只调整安全边界，不增加产品按钮或提示。iOS HIG / WidgetKit 仅应用内容优先和安全区域原则，avoid-ai-design 按现有组件范围复查，没有引入通用卡片、渐变或装饰。

## 平滑动画交付验证

本轮只改显示层动画与 `TaskbarAvoidanceProbe.cs`。先在已提交基线及当前工作区分别构建，再从现用自编组件发布包对应的隔离源码复制独立副本，仅替换这两个文件构建最终完整包和单文件；源码复制前后摘要核对。保留已交付自编组件、壁纸、看图能力，没有发布并发恢复/持续任务的未提交源码，也没有修改服务器。

- 最终两版 `--taskbar-smoke` 各 **42项通过**，记录57组原生坐标，其中上移/恢复各22组中间帧；逐帧检查输入条/底栏位移相同、底栏两层完全对齐、原生尺寸/裁剪高度/样式/可见性保持，另验单向运动、首帧连续、快速反向、移动中重绘、减少动画、精确恢复及动画中关闭清理。
- 最终完整包聊天开合/输入/滚动/取消回归通过（93组视口坐标），活动关闭和底栏真实图标/透明合成回归通过。已查看上移、恢复中间位置与最终位置的真实WPF内容合成预览，保持紧凑界面与间距；图片中的任务栏为注入边界，实际Shell边界另行读回。系统任务栏完整出现/收起过程未录制，多设备/其他Windows版本仍未验收。
- 单文件首次验证在进入应用前因测试脚本 `DOTNET_BUNDLE_EXTRACT_BASE_DIR` 使用正斜杠路径，在运行时解包阶段发生原生栈溢出；宿主跟踪明确停止于解包。仅将测试路径规范化为Windows绝对路径后，同一二进制42项通过；生产程序源码未增加任何绕过。
- `artifacts/app` 22个发布文件及 `artifacts/exe/Aurora.exe` 已更新并核对摘要；PID25440正常关闭，最终独立启动PID22872，命令会话结束后仍运行，原生主窗口可见且已挂载。初次命令会话内启动随后结束，改为不继承命令会话句柄/生命周期的启动；程序继承正常用户临时目录。既有配置/账号/聊天/偏好文件摘要全部保持。回退包在 `artifacts/backups/taskbar-motion-20261013/`。

本轮证据在 `artifacts/evidence/taskbar-motion/final/`：两版坐标/检查/PNG、聊天与底栏回归、`published-source.json`源码基线摘要和`deployment.json`发布/数据摘要。缓存副本已清理；持久证据与回退包保留。

解耦复查：**通过（本轮调用链）**。检查最终diff及App/DockHost→DesktopLayer、聊天Reveal、Place/LayoutBounds和Closed路径；当前/目标/时钟/批次归显示层，系统动画偏好通过只读委托可替换。未新增反向依赖、共享全局状态或持久字段。成功、读取失败、快速反向、减少动画和关闭路径有原生检查；原有Explorer父容器/主屏布局依赖保留，原生批次API资源不足的失败未强制注入。

## 初版避让验证（历史）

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
