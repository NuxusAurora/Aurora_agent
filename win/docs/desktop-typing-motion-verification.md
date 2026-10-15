# 桌面打字图标旋转 · 2026-10-13

Windows桌面输入条复用网页的打字节奏：输入加速、停输后持续同向减速，直接停到原始对称朝向。light按120°、pro按60°自然停正，转速最多600°/秒；减速中再输入从当前角度和速度继续。只旋转已有Aurora标志，不增加文字、配色、装饰或改变360×44紧凑入口。

## 回车发送连续加速（2026-10-15）

发送入口不再先将打字角度归零。`StartThinking` 在同一 Dispatcher 回合接收当前输入角度和速度，释放输入计时器，再创建思考时钟；动画基值也设置为接收角度，避免首个时钟采样前出现归零帧。Light 与 Pro 项目发送入口均复用此交接。

正在输入旋转时发送，以当前速度用120ms余弦曲线加速至660°/秒，再用780ms平滑降至75°/秒，衔接既有2.4秒思考循环的起点速度。没有输入旋转的程序调用保留原180ms起转。没有新增请求延迟、业务状态或持久化；回调仍受原有代次检查约束，取消/关闭沿用既有时钟清理。

`--typing-smoke` 增加 Light/Pro 接续角度、连续向前、加速和回到正常速度及取消释放检查。速度尾段按时间窗口测量，避免 Dispatcher 与 WPF 动画时钟不同步造成单帧速度尖峰。窗口验收沿用 InputProbe 的普通窗口/桌面挂载两种验证分支。候选验证与最终安装状态在本节更新；初次回归遇到失焦重置，帧记录确认是原有失焦清理，未放宽方向检查。静态PNG已查看，连续观感仍待用户实际确认。

自包含单文件候选的 `typing`、`variant`、`project` 三组检查全部退出0（总计51.34秒），含既有自然停正、失焦/隐藏/禁用、取消与关闭、项目会话切换回归。后续 main 复验与安装回执保存至 `artifacts/evidence/enter-spin-20261015/`；本节不把技术采样当作连续视觉验收。

最终交付：`ca9632d` 已在 main。共享工作区打包时出现另一任务未提交的 `WidgetLayout.cs` 改动，拒绝的产物未安装；保留外部改动，使用 ca9632d 的独立 detached worktree 构建准确源码候选。该单文件再次通过 typing（140项）、variant、project 三组验收，总计52.39秒。正式路径 `C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe` 已安装启动，版本 `2.0.2+ca9632d35711da3b3cb794cf0e7e314a055c7d42`，PID41692，响应及可见窗口检查通过。正常退出旧版后备份程序和数据至受限ACL的 `C:/Users/jacky/AppData/Local/AuroraDeploymentBackups/client-install-c6502333500f405c82db59385f589f02/`；安装前后数据摘要一致。未发布服务器，未包含另一任务的组件布局改动；实际连续观感待用户确认。

解耦复查：通过，范围为两个发送入口、输入角度/速度、StartThinking 与 ResetMark/SettleMarkAsync、项目视图忙碌状态切换和专项探针。依赖方向保持请求/项目视图调用窗口显示层，显示层不调用账号、网关或存储；无新增全局状态、订阅或计时器。原停止与销毁负责释放输入计时器/思考时钟，代次检查阻止旧起转回调复活。

## 连续旋转自然停正（2026-10-13）

本轮删除独立420ms纠正曲线，复用原DispatcherTimer，由仍在转动时的角度/转速计算前方正位和连续减速时长。公式、网页专项及显示层边界集中见[网页自然停正](logo-motion-verification.md#连续旋转自然停正2026-10-13)。旧版下方候选/24项与回位说明保留为历史证据；本轮最新完整包在`artifacts/typing-natural-stop/app/`，单文件在`artifacts/typing-natural-stop/exe/`，使用相同`--typing-smoke <独立目录>`入口复验。

独立快照以72aa1f1为基线，仅覆盖本任务两个动效源码与两个专项检查文件，不包含活动任务尚未提交的App/MainWindow、启动、任务和登录改动。Release完整包成功，27项真实WPF检查通过，light/pro额外逐帧检查同向、速度单调减小、无停后再动以及清理，续输/删除/动画优先/失焦/隐藏/取消保持。删除检查明确重新取得输入焦点，避免等待期间焦点变化影响原生命令。实际PNG已检查，入口尺寸和品牌几何保持，最终恢复正三角/六角太阳。证据在`artifacts/typing-natural-stop/evidence/desktop-v3/`的typing、关闭及两份stop-frames JSON和PNG。

自带运行时单文件也成功发布，`evidence/single-file-v3/`的27项及关闭清理通过。此前单文件采样因输入失焦中断：诊断帧显示focused=false、speed=0与clean=true，触发的是原有失焦清理；同一候选在保持焦点的连续验收中通过，没有修改生产动效或放宽方向/减速断言。专项现在保存step、前帧角度、焦点及清理状态，便于区分中断和曲线异常。

本次解耦复查通过：只改变原MainWindow.TypingMotion的减速状态与数学计算，无调用方/持久化/平台依赖变化；原取消、关闭和静态订阅清理保留。结果归属于上述独立候选，未覆盖其他任务拥有的正式app/exe或部署网关；当前并行新增功能的组合未由本轮验收。

## 入口与验证

- `src/ClearDesk.Desktop/MainWindow.TypingMotion.cs`：WPF显示层拥有事件时间、输入意图、转速、回位和独立DispatcherTimer。
- `MainWindow.xaml`：品牌标志新增独立的整体`TypingRotation`；原思考、模式切换和长文提示Transform保持自己的归属。
- `TypingMotionProbe.cs`及App的`--typing-smoke`：独立数据、Mutex与测试规划器，不调用模型或实际系统工具。
- 已验证完整候选：`artifacts/desktop-typing-motion/app/Aurora.exe`；自带运行时单文件：`artifacts/desktop-typing-motion/exe/Aurora.exe`。

从Git根目录运行，输出目录必须独立：

```powershell
rtk proxy dotnet publish win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path "$env:TEMP/codex-work/aurora/desktop-typing-motion/build" -o win/artifacts/desktop-typing-motion/app --nologo -p:DebugType=None -p:DebugSymbols=false
rtk proxy win/artifacts/desktop-typing-motion/app/Aurora.exe --typing-smoke "$env:TEMP/codex-work/aurora/desktop-typing-motion/typing"
rtk proxy win/artifacts/desktop-typing-motion/app/Aurora.exe --variant-smoke "$env:TEMP/codex-work/aurora/desktop-typing-motion/variant"
rtk proxy win/artifacts/desktop-typing-motion/app/Aurora.exe --message-smoke "$env:TEMP/codex-work/aurora/desktop-typing-motion/message"
rtk proxy win/artifacts/desktop-typing-motion/app/Aurora.exe --message-close-smoke "$env:TEMP/codex-work/aurora/desktop-typing-motion/active-close"
rtk proxy pwsh -NoProfile -File win/scripts/publish.ps1 -OutputDirectory win/artifacts/desktop-typing-motion/exe -ArtifactsPath "$env:TEMP/codex-work/aurora/desktop-typing-motion/build"
```

## 实际结果与预览

Release完整包与自带运行时单文件均成功。两种候选各通过24项打字检查与关闭清理：WPF真实中文TextComposition编辑、程序赋值不触发、快打加速/上限、停输释放计时器并归位、回位途中续输、原生删除、light/pro、聊天点击/切换/思考优先、只读/禁用/失焦/隐藏/取消。既有variant、message及active-close探针通过，记录开合、旧记录滚动、长文提示、取消、原生可见区和全部原动画关闭清理保持。

稳定证据在`artifacts/desktop-typing-motion/evidence/typing-v2/`和`single-file/`的`typing-smoke.json`、`typing-close.json`及PNG；回归在`variant/`、`message/`、`message-active-close/`。实际WPF PNG已检查：紧凑深色输入条没有新增内容，旋转时图标完整，light最终恢复正三角形，pro沿用六角太阳与既有顶部切换。连续角度/速度样本验证减速；没有用编译结果代替视觉验收。

原生输入事件后100毫秒内的TextChanged才计入；直接赋值与清空不误转。IME更新/提交的12毫秒内重复事件合并，粘贴/剪切/撤销/重做走WPF命令意图，不读取文本或剪贴板内容。源码已处理系统关闭动画与设置变更清理；本机设置为允许动画，没有修改全局设置，系统关闭动画的真实切换仍待人工验证。当前检查为WPF合成中文输入，不代表所有第三方IME、多屏或不同DPI均验收。

## 解耦复查

结论：本次范围通过。检查MainWindow构造/提交、AgentVariant、MessageExpansion、XAML独立Transform及新动效模块的最终差异和直接调用方。新模块只获取WPF输入事件时序、系统动画偏好和同窗口既有忙碌状态，只写自己的整体旋转；不调用Core、Controller、Planner、网关、凭据、存储或配置，未添加业务事件总线、外部依赖或平台互引。

动画停止后Tick解除并丢弃计时器；提交、取消、点击、模式切换和窗口关闭均走明确清理入口。关闭还解除StaticPropertyChanged静态订阅和输入监听。原请求/切换动画优先，输入时暂停中心溢出提示，归位后通过既有显示刷新恢复；这是同一个窗口内必要的动画仲裁。单文件与完整包的取消/关闭检查给出实际资源清理证据。

设计复查采用既有app-component的局部调整：系统字体、原深色/浅色图形、固定布局与品牌几何保持，只增加用户要求的输入反馈；无新增P0或散乱装饰。Apple及WidgetKit指导只应用内容优先、克制反馈、减少动画和禁用状态原则，iOS平台评分不适用于WPF。

## 交付与并发范围

未修改Mac或封存恢复内核。未部署服务器或覆盖正式`artifacts/app`、`artifacts/exe`：workbook已有正式发布任务拥有这些共享位置，应由其统一更新。候选包与证据保留；问候/聊天选择及发布任务的源码、文档和Git暂存改动均保持。本任务只提交打字动效及对应入口、验证和运行交接条目。

验证完成后，已登记的启动动画任务继续修改同一XAML和其他源码；其新增变换与控件保留在工作区，没有混入打字提交。本轮结果对应上列实际候选，不声称后续启动动画组合已验收。
