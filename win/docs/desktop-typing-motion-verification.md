# 桌面打字图标旋转 · 2026-10-13

Windows桌面输入条复用网页的打字节奏：输入加速、停止后减速，再用420毫秒平滑回到原始朝向。light按120°、pro按60°对称归位，转速最多600°/秒；回位中再输入从当前角度继续。只旋转已有Aurora标志，不增加文字、配色、装饰或改变360×44紧凑入口。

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
