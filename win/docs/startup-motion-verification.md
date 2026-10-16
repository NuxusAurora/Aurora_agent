# Windows启动展开与欢迎语

## 2026-10-16：启动探针对齐当前窗口结构

仅修改 `StartupMotionProbe.cs`，生产 App、MainWindow、DesktopLayer、动画时序与账号/数据行为未改。旧探针把独立顶层窗口当作桌面子窗口，强取 `VisibleBounds.Value`、检查父宿主区域并用旧 `Attach` 创建测试窗口；另把已为52的紧凑高度固定写成44。

探针改用现有 `SurfaceViewportBounds` 和主 HWND 圆角区域，逐帧检查顶层身份、父级不变、原生分配不变、右/下沿固定、宽度单调、裁剪与命中边界；高度取动画前实际值。测试窗口复用 `AttachStandalone`、尺寸/模式绑定与独立数据目录；减少动画在Light验证，Pro按生产行为跳过Light启动呈现并保留原生边框。测试窗口和GDI句柄在结束/失败时清理，真实键盘输入不进入测试草稿。

修复前空值失败保留于迁移验收证据，过渡修订的44高度断言失败也保留。修订后首次通过324项、42帧，欢迎语、错误优先、历史点击中断、活动关闭、隐藏恢复、存储失败与非法宽度检查均通过；小球与完整欢迎截图已目检。最终main候选及启动/打字/消息/模式切换/首次说明复验回执统一在 `win/artifacts/startup-probe-20261016/`；逐帧采样数量随执行时序变化，以 `evidence/main/results.json` 及 `startup/startup.json` 为准。下文保留2026-10-13的历史实现/验收，不作为当前窗口挂载契约。

解耦复查：通过，范围为探针到既有窗口装配、只读原生几何与启动生命周期。仅诊断入口受影响，无生产入口/共享状态/网络新依赖；测试存储独立，新增窗口和区域句柄归探针清理。此次不安装客户端、不发布服务器。

2026-10-13。仅修改Windows显示层；正式运行包由共享workbook中的统一发布任务占用，本任务交付独立候选，不替换`artifacts/app`或`artifacts/exe`，不部署网关。

## 行为与入口

启动先显示右端32逻辑像素的深色小球，包住当前light/pro标志；停留180ms后，标志向左旋转一周，深色背景块和圆角边框在820ms内同步向左展开成原输入条。右边缘与下沿固定，原生窗口尺寸不变。开始输入、点击标志、模式切换或请求立即完成展开并让位；隐藏、关闭及异常清理计时器，重新显示恢复完整视口。Windows关闭客户端动画时直接显示最终形态。

首次实际呈现显示“欢迎，指挥官。”；后续有已保存Aurora账号名时显示“欢迎，账号名。”，无账号名继续显示指挥官。欢迎语是短暂界面文字，开始输入、点击或新错误时让位；清空输入不重新出现，不写聊天记录或规划上下文。

源码：`MainWindow.StartupMotion.cs`拥有显示、计时器与独立平移/整体旋转；`StartupGreetingPreferences.cs`只在`%LOCALAPPDATA%/ClearDesk/startup-welcome.txt`原子保存版本标记`1`。App从已有GatewaySettings只读快照传入账号名，既有账号/DPAPI/网关协议不变。`DesktopLayer.Reveal`新增可选的右端固定视口宽度，`VisibleBounds`与原生圆角区域一致；`MainWindow.ChatMotion.CapturePanel`只用于验证截图，按实际区域保留透明边缘。

独立自包含单文件：`artifacts/startup-motion/exe/Aurora.exe`。动图：`artifacts/startup-motion/startup-demo.gif`。候选来源为已提交`72aa1f1`加本任务源码补丁，来源与补丁摘要保存在`artifacts/startup-motion/source.json`及`source.patch`；不包含其他聊天正在实施的任务跟进功能。

## 验证

Release发布成功。最终单文件232项检查（含35帧）通过：首次/后续账号名、原生窗口尺寸固定、右端锚点、逐帧单调展开、背景块/边框同宽、区域外不命中、减少动画、输入让位、错误优先、历史点击、活动关闭、隐藏后显示恢复、存储失败与无效视口拒绝。最终单文件检查及截图在`artifacts/startup-motion/final-evidence/`，五个专项进程退出码均0，JSON回执均成功；打字24项、聊天96帧及模式/活动关闭回归通过。

现有聊天开合、打字、模式切换与活动关闭专项同时回归；动图及小球/中间展开/指挥官/账号名实机WPF截图已目视检查。背景颜色、字体和几何沿用原Aurora，背景/边框与标志共用进度，不添加装饰渐变、说明文案或新依赖。

曾复现隐藏中断后重新显示仍为小球宽度；根因是隐藏时避免写不可见容器，而再次显示未恢复原生裁剪。新增显示事件恢复完整视口后对应回归通过。实际切换Windows全局减少动画设置未操作，使用同一生产入口的显式禁用参数验证最终形态。

复验（从win目录，输出路径需无空格或由调用方正确引号传参）：

```powershell
rtk proxy artifacts/startup-motion/exe/Aurora.exe --startup-smoke C:/Temp/aurora-startup-check
rtk proxy artifacts/startup-motion/exe/Aurora.exe --message-smoke C:/Temp/aurora-message-check
rtk proxy artifacts/startup-motion/exe/Aurora.exe --typing-smoke C:/Temp/aurora-typing-check
rtk proxy artifacts/startup-motion/exe/Aurora.exe --variant-smoke C:/Temp/aurora-variant-check
rtk proxy artifacts/startup-motion/exe/Aurora.exe --message-close-smoke C:/Temp/aurora-close-check
```

## 解耦复查

通过，范围为App→欢迎偏好/显示层→DesktopLayer及既有输入、模式、聊天调用方。姓名只作为显示字符串注入；启动记录不保存姓名、密码、凭据或领域状态；Core、Planner、工具和网关无本任务变更。欢迎不调用模型或存储聊天，计时器/事件在关闭解除，隐藏后晚回调不重新展示欢迎。DesktopLayer只接收几何值且沿用区域句柄成功移交/失败释放；原高度视口兼容。必要依赖保留现有MainWindow显示生命周期及固定输入条布局，未新增公共管理器或反向调用。
