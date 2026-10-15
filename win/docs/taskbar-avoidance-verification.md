# 系统任务栏避让 · 2026-10-13

## 原生 Light 恢复避让 · 2026-10-15

`App` 的普通窗口注册显式开启任务栏避让。`DesktopLayer` 为无标题栏的原生 Light 保留屏幕锚点及临时偏移，Pro 原生标题栏不参与避让；父窗口、尺寸、焦点、置顶和桌面底栏占位契约保持。原生窗口直接使用屏幕坐标，Explorer 子窗口转换至父坐标，按实际父窗口分别提交定位批次（Win32 不允许不同父窗口共用一个批次）。Place/ResizeSurface 沿用当前偏移，关闭最后一个参与窗口释放监听和采样；不读写账号或对话数据。

`--taskbar-smoke <独立目录>` 已改用真实原生 Light，覆盖任务栏出现/收起/快速反向、历史展开、尺寸更新、模式切换、托盘隐藏、读取失败和关闭清理。首次混合父窗口批次在无遮挡断言失败，分组修复后通过。合成预览已检查紧凑条与灰色模拟任务栏的间距；本次未操作真实任务栏开合，保留真实 Shell 读取/监听验证，完整系统动画观感不冒称已验收。证据保存至 `win/artifacts/evidence/light-taskbar-native-20261015/`。

解耦复查通过，范围为 App 注册→DesktopLayer 原生/桌面定位及 Taskbar/Resize 生命周期；沿用可注入的任务栏读取与位置订阅，不新增 Core、网关、对话或全局可变状态依赖。共享偏移与 Explorer 宿主是既有保留依赖。WorkWindowProbe 将过期的44高度断言改为切换前的实际紧凑高度，当前界面高度不变。

最终源码 `47e277c` 已在 main；其自包含候选通过任务栏59项/113组帧记录及原生窗口/托盘79项检查。正式目录 `C:/Users/jacky/AppData/Local/Programs/Aurora` 已安装同一完整4文件载荷并启动，版本 `2.0.0+47e277c`，PID33896，响应且窗口可见。339个用户数据文件在程序退出、备份及程序替换后逐文件摘要一致；运行时恢复日志有独占锁，不在运行中再次哈希。受限ACL备份位于 `%LOCALAPPDATA%/Aurora-Backups/light-taskbar-native-20261015-47e277c-verified`，原有历史回退包原样保留，未发布服务器。安装中曾因运行锁检查恢复旧程序，并因空间不足停止一次不完整备份，均未覆盖用户数据；清理本任务失败副本和构建缓存后完成安装。实际回执在上述证据目录的 `install-receipt.json`。

## Win 键开合修复（当前）

实机复现了按 Win 打开菜单时不避让、收起时先跳高再回落。只读记录确认：菜单期间 `EnumWindows` 暂时漏掉 `Shell_TrayWnd`，但已知 HWND 仍可见、无父窗口且 `GetWindowRect` 返回 y=1904；旧发现路径返回空集合，让两者回到原位。菜单关闭后任务栏重回枚举，才触发上移和回落。修复前记录有12次“可见任务栏存在但枚举遗漏”。

`WindowsTaskbar.Handles` 改用 [FindWindowEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-findwindowexw) 直接按 `Shell_TrayWnd` / `Shell_SecondaryTrayWnd` 查找；不再以 [EnumWindows](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumwindows) 的顶层桌面应用列表作为可见任务栏清单。发现不依赖旧 HWND 缓存、键盘钩子或开始菜单状态，启动时也使用同一路径。可见性、显示器裁剪、隐藏激活条与DPI规则不变。`DesktopLayer.Taskbar` 的唯一偏移、位置监听、约60Hz采样和三个容器同帧移动继续复用。

- 用户实际用 Win 键开合时，完整包完成 **3054项检查 / 3000次实机采样**：直接查找持续发现任务栏，31次原生位置事件、18个输入条位置；同步偏移不一致0次，任务栏退下期间输入条向上跳动0次，最小间距24物理像素（本机200%缩放）。已知任务栏窗口身份另行读回，避免“空边界”误通过。
- 单文件完成53项原生检查 / 113组坐标，99个模拟曲线帧的出现、收起、反向、重绘及关闭清理通过。WPF合成预览仍保持现有紧凑尺寸、品牌、颜色和内容层级，无新增界面文案；预览中的灰条是注入边界。
- 第一轮实机探针严格比较两个不同时刻的任务栏矩形，在移动期间报告不匹配；探针改为检查已知 HWND 是否持续被发现，避免几何采样竞态。生产修复没有因此加入延时或额外缓动。
- 已核对并更新 `artifacts/app` 22文件和 `artifacts/exe/Aurora.exe`；旧PID30668正常关闭，新PID39612独立启动、主窗口可见且已挂载，跨命令仍运行。持久数据摘要保持。回退包：`artifacts/backups/taskbar-keyboard-20261013/`；证据：`artifacts/evidence/taskbar-keyboard/final/`（修复前记录、实机/单文件检查、汇总、发布源码与部署摘要）。

本次仅修改 `WindowsTaskbar.cs` 与 `TaskbarAvoidanceProbe.cs`；发布继续使用现用自编组件版 `ea1ccdb` 源码及已交付的三个任务栏文件，不发布并发恢复、持续任务或登录改版候选。

解耦复查：**通过（本次直接调用链）**。已检查两文件diff及 App/DockHost→DesktopLayer、Place/LayoutBounds、Reveal/Closed；外部窗口身份和几何只由Windows适配器读取，显示偏移/计时器/订阅生命周期仍由DesktopLayer拥有。无新增跨功能状态、资源或反向依赖，关闭与失败保持路径沿用已通过的原生回归。保留既有Explorer容器和主屏布局依赖。实机坐标验证支持本机 Win 开合无遮挡与同步；未录制桌面合成层的完整开启动画，其他设备/Windows版本未验收。

复验：`--taskbar-smoke <独立目录>`；`AURORA_TASKBAR_LIVE_CHECK=1` 开启3000次被动采样，出现 `live-ready.json` 后由用户用Win键开合。该入口只写指定验收目录，不读写个人配置、不注入系统输入。

## 先前逐帧跟随实现与验收（历史）

系统底部任务栏出现和收起时，Aurora 输入条、底栏图标与命中层跟随 Shell 当前报告的边界同步移动，最低窗口预留 12 个 WPF 逻辑像素。取消原来的 80ms 检测后另播 260ms 动画，避免应用追赶任务栏时被遮挡；移动曲线由系统位置变化决定。系统直接显示或隐藏时立即避让或恢复，快速反向没有独立动画积压。

## 当前实现与责任契约

- `WindowsTaskbar` 只读边界并拥有可销毁的位置事件订阅。[SetWinEventHook](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwineventhook) 使用进程外 `EVENT_OBJECT_LOCATIONCHANGE`，只响应系统任务栏的窗口对象，跳过自身进程。回调委托显式保活，在订阅的 WPF 消息线程执行；注册失败释放委托根，解除失败保留根并诊断，不让原生回调指向已回收对象。
- `DesktopLayer.Taskbar` 拥有唯一显示偏移、位置订阅和约60Hz补充采样。位置事件立即重读边界，无独立目标、缓动时钟或持久状态；重入保护避免自身批次回调重复计算。按原始锚点预留间距，不等到相交才上移。最后一个受管容器关闭停止 Tick 并释放订阅，读回失败保留最后成功的位置。
- 三个同父容器继续由 `DeferWindowPos` 一次提交，成功后才发布偏移；只移动、不缩放，不改变焦点、裁剪或透明合成。`Place` 沿用当前显示偏移，`LayoutBounds` 还原布局锚点，`VisibleBounds` 返回实际显示区域。App、DockHost、聊天 Reveal 的契约保持。
- UI 维持现有紧凑尺寸、系统字体、颜色和品牌图形，仅落实安全区域与同步移动。iOS HIG / WidgetKit / avoid-ai-design 在本次组件范围使用，没有新增产品解释文案或装饰。

## 当前验收与发布

从现用自编组件版对应的 `ea1ccdb` 隔离源码构建，仅覆盖 `DesktopLayer.Taskbar.cs`、`WindowsTaskbar.cs` 和 `TaskbarAvoidanceProbe.cs`。不修改 Mac、Core、规划器、工具、恢复内核、服务器或用户持久配置，不把其他活动任务的源码编入发布包。

- 完整包与自包含单文件 `--taskbar-smoke` 各 **53项通过**，各113组坐标记录。模拟系统曲线上移、收起与中途反向合计99个采样帧：每帧不相交、同步位移、底栏命中层一致、安全间距、原生尺寸/44高视口/样式/可见性保持。另验边界突变、无事件采样、重绘/重建、连续切换、读取失败保持、关闭释放与无迟到回调。
- 真实 Shell 监听注册、释放和当前边界读回通过。可选 `AURORA_TASKBAR_LIVE_CHECK=1` 被动采样900帧通过；期间任务栏保持隐藏，没有位置事件，**不能据此证明真实系统整段动画逐帧无遮挡**。Computer Use 已做窗口观察，未注入鼠标/键盘；系统任务栏不在可直接操作的窗口列表中。实际系统动画及其他设备/Windows版本仍待视觉验收。
- 聊天开合/输入/滚动/取消回归通过（93组视口坐标），活动关闭及底栏图标/透明合成回归通过。已查看移动中真实 WPF 内容与 HWND 坐标合成预览，间距和紧凑布局保持；图片中的灰色任务栏是注入边界，不能作为真实桌面录像。
- 本机完整包22文件和单文件已更新，部署前逐一核对上一版摘要。部署时旧程序未运行，新 PID30668独立启动并核验原生主窗口可见、已挂载；配置/账号/聊天/偏好摘要保持。回退包在 `artifacts/backups/taskbar-follow-20261013/`，证据在 `artifacts/evidence/taskbar-follow/final/`。程序继承正常用户临时目录，无任务缓存生命周期依赖。

解耦复查：**通过（本次直接调用链）**。检查三文件最终diff及App/DockHost→DesktopLayer、Place/LayoutBounds、Reveal/Closed路径；显示状态归DesktopLayer，外部几何与订阅均可注入，资源归Windows适配器，无反向依赖、全局管理器或持久字段。逐帧功能通过与解耦结论分别成立。保留原有Explorer父容器/主屏布局依赖；原生API资源不足、强制解除失败未注入，真实系统整段动效未验证。

## 上一版独立平滑动画（历史）

上一版系统底部任务栏弹出时，Aurora 输入条和软件底栏共用 260ms 缓入缓出进度上移，底栏图标与命中层同步；任务栏收起后平滑恢复原始位置。下方保留当时的实现与验收记录，当前行为以上方为准。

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
