# Aurora-light / Aurora-pro · 2026-10-12

## 2026-10-14 实机回执修订：先压到单行，再横向缩短

用户在上一轮本机测试后确认动画已恢复但仍有卡顿，并明确要求 Pro→Light 必须先下降到最低单行高度，再开始横向缩短。探针读回显示，旧实现虽然把 WPF 可见内容从 Pro 高度降到了 `44`，独立原生 HWND 高度却在整个动画期间一直保持 `880`，直到最终换回桌面宿主才跳变；因此视觉顺序和原生窗口实际尺寸不一致。

现在 Pro→Light 的第一阶段会同步缩小 WPF 内容与原生窗口高度，宽度保持不变；到达 `44` 逻辑像素后进入短暂 `one-row` 停稳阶段，随后才开始横向缩短。最终先以真实单行尺寸提交桌面锚点并切回桌面宿主，再恢复宿主内部用于展开聊天的隐藏分配高度，避免最终帧闪回高窗口。Light→Pro 仍保持先横向展开、再向上升高的原顺序。没有更改颜色、形状、文字或数据契约。

新增 `--work-smoke` 原生窗口逐帧回归：本机 200% DPI 下，Pro→Light 采样为 `(宽度, 可见高度, 原生高度)`：`(680,505.1,1012)`、`(680,340.3,682)`、`(680,152.7,306)`、`(680,77.8,156)`、`(680,44,88)`，之后才出现 `(670,44,88)`、`(609.5,44,88)`、`(520,44,88)`。断言同时要求横向缩短期间原生高度始终保持单行。隔离 Release 构建、`--work-smoke` 和 `--variant-smoke` 均通过；`pro-to-light-12.png` 为全宽单行中间帧，`pro-to-light-24.png` 为缩短后的单行帧。

解耦复查通过：`MainWindow.ProSize` 继续单点拥有动画阶段、目标尺寸和最终宿主切换时机；`DesktopLayer` 仍只执行显式尺寸、屏幕锚点和父子宿主变更。本次没有新增共享状态、接口、Core、网关或数据依赖。下一步仅剩用已提交源码生成自包含候选、替换本机测试安装并由用户实机确认主观流畅度。

## 2026-10-14 实机回执修订：恢复动画与精确归位

用户实机截图确认上一轮虽不再直接消失，但 Pro→Light 没有尺寸动画、Light 归位偏移，且 Pro 忙碌时顶部“×”没有回到 Light。根因分别为：上一轮把尺寸切换强制改为无动画；动画帧的可见高度经 DPI 对齐后偶尔比实际 HWND 高 `0.066` 逻辑像素，触发 `DesktopLayer.Reveal` 越界并终止进程；`SetParent` 后反读 `Window.Left/Top` 得到子窗口坐标，覆盖了宿主保存的屏幕锚点；顶部“×”复用普通模式选择，因忙碌保护被拒绝。

现在尺寸动画全过程留在当前宿主，最终帧先提交目标尺寸、裁剪与屏幕锚点，再切换桌面/独立窗口所有权。动画分配高度向上取整，避免 DPI 半像素越界。`ResizeSurface` 显式接收屏幕锚点，`SetStandalone` 使用切换前保存的屏幕坐标；两条路径都不再在换父窗口后反读 WPF 坐标。顶部“×”与 `SC_CLOSE` 共用退出 Pro 边界：空闲时播放回 Light 动画；请求中先取消、清理请求和排队调整，再播放动画并回到 Light。普通模式选择的忙碌保护保持不变。

隔离 Release 发布、`--work-smoke` 与 `--variant-smoke` 通过。真实原生坐标回归读回：初始 Light 与三条返回路径（模式选择、系统关闭、顶部“×”）最终均为同一 `IconRect`；双向切换均采到至少三帧单向尺寸变化，Pro 重返保存的尺寸和屏幕锚点。忙碌请求中点击“×”会取消请求、清理动画并落到 Light。实际过渡帧已检查，沿用既有单色标志、圆角输入面和先旋转后收放节奏，没有新增装饰或说明文案。

解耦复查通过，范围为 `MainWindow.AgentVariant`、`MainWindow.ProSize`、请求 finally 与 `DesktopLayer.SetStandalone`。偏好仍由 `AgentVariantPreferences` 单点拥有；请求取消只设置明确的“清理后回 Light”意图，真正模式提交仍走 `SelectAgentVariant`；原生父子关系和屏幕锚点仍只由 DesktopLayer 管理。无新增 Core、规划器、网关或全局共享状态依赖。

## 2026-10-14 Pro 独立窗口退出与无卡顿切换

> 本节记录第一轮修复及当时证据；其中“无尺寸动画的原子切换”已被上节实机回执修订，不代表当前实现。

用户反馈 Pro→Light 切换卡顿后入口消失，Light→Pro 也有卡顿；并明确要求 Pro 像普通应用一样，关闭 Pro 或点击切换都回到 Light，而不是退出 Aurora。

根因位于 2026-10-14 新增的独立窗口宿主切换：同一个 HWND 在 760ms 尺寸动画中途从普通顶层窗口重新挂入 Explorer 桌面容器，父子样式、容器可见区域和尺寸逐帧交错更新。现改为模式选择时原子提交窗口尺寸与宿主，保留轻量标志动画；回到桌面宿主时先完成父子关系、位置、尺寸和裁剪，再显示容器。Pro 顶层窗口使用 AppWindow 身份并移除 ToolWindow 身份，可正常进入任务栏；系统关闭命令（Alt+F4/任务栏关闭）和新增的顶部“×”都切换到 Light。更多功能中的“退出 Aurora”、托盘退出及更新/重启流程仍按原契约退出整个程序。

隔离 Release 发布通过。`--work-smoke` 通过，包括双向切换在同步 200ms 阈值内完成、Pro 独立窗口/任务栏身份、Light 桌面挂载和占位、系统关闭→Light、顶部“×”→Light、草稿与 Pro 尺寸保留。`--variant-smoke` 通过原有标志动画、快速反向、忙碌保护和关闭清理。实际 `pro-chat.png` 已检查，新增关闭操作位于模式栏右侧，未遮挡模式选择、更多功能、会话标题或输入区。

`--message-smoke` 在本次修改前后的程序集均于同一旧断言失败：探针期待用户发言者为“你”，当前聊天记录实际为“用户”；失败位置为 `MessageExpandProbe.cs:293`，不是本次宿主或切换回归。该既有测试漂移未纳入本修复。

解耦复查通过，范围为 `MainWindow.AgentVariant` → `MainWindow.ProSize` → `DesktopLayer.SetStandalone`。模式偏好仍由 `AgentVariantPreferences` 单点拥有；MainWindow 只编排模式命令和窗口生命周期，DesktopLayer 独占 Win32 父子关系与样式。系统关闭钩子只在 Pro、空闲且收到 `SC_CLOSE` 时转成 Light；忙碌请求、明确退出和关闭清理不改变。未新增 Core、规划器、网关或全局可变状态依赖。

## 本次范围

点击输入条标志展开聊天，在顶部选择 Aurora-light 或 Aurora-pro。light保留三个三角角块，pro围绕同一中心六边形增加另外三个角块，六条边都有三角形。选择保留草稿/当前聊天/桌面状态，收起后仍显示对应标志，重启恢复。忙碌时禁用选择，结束/取消恢复；两种标志共享现有思考时钟和缩放，分别按120°/60°对称回位，所有七个形状在关闭时清理。

用户反馈底部被切断后，实际WPF布局读回发现28高的MarkToggle位于24高输入行，LayoutInformation.GetLayoutClip返回裁切几何。将纵向padding从3减到1、输入行最低高度从24改到28，展开高度测量同步使用16的外框开销；保持360×44窗口和28×28图标。修复后紧凑/展开真实控件的图标完整，裁切断言通过。

## 验证

Release隔离源/输出构建通过；原有聊天展开及pro的160帧动画回归通过。实际控件渲染已检查：单色、系统字体、两项有图标的选择、明显的选中和键盘焦点、独立滚动记录；仅按已有设计系统做局部增加，未发现通用渐变/玻璃/重复卡片等模板视觉。选项只显示Aurora品牌名称。

`--variant-smoke`验证3/6角块、固定紧凑尺寸和底部无裁切、草稿/聊天保留、保存/重载、无效配置默认light、写入失败保持原选择、请求期间禁用（包括事件绕过保护）、30帧七图形同步缩放与固定中心、取消恢复、pro请求途中关闭等待清理。`--message-smoke`以保存的pro偏好运行为聊天回归，检查全文/滚动/输入/提示/反向过渡/原生尺寸以及160帧共享时钟。

```powershell
dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <独立构建目录> -o artifacts/variant-app --nologo
artifacts/variant-app/Aurora.exe --variant-smoke <独立新目录>
artifacts/variant-app/Aurora.exe --message-smoke <另一个独立新目录>
```

两个入口共用消息验收互斥量，需串行。正式实例可以继续运行，探针位于上半屏；不调用真实AI、不整理桌面、不发送原生鼠标/键盘。预览和JSON回执在 `artifacts/evidence/agent-variant/`，独立程序在 `artifacts/variant-app/`。真实鼠标切换和最终桌面观感仍由使用者确认；控件预览、原生容器读回和编译分别作为各自的证据。

源码提交8bf1ef0。候选基于已提交聊天/Luna源，只加入本任务改动，运行验收使用正式Core；未纳入进行中的上下文/图标和后续聊天闪烁修改，保留其工作区内容。正式输出释放后正常关闭、只替换Aurora.dll并重新打开为14560；字节摘要与验证候选一致，正式Core摘要未变，WPF→ClearDesk.DesktopHost→Progman挂载和可见性确认。回执 `artifacts/evidence/agent-variant/deployment.json`，Aurora.dll SHA256为 `9AC79994D95BB3AD342C7E69FC0CD0995592287B488C494F0C06B1E85177D402`。构建后其他任务继续修改源码，本次测试结论只对应该候选/正式产物，不覆盖后续改动。

## 解耦复查

通过，范围为App→偏好适配器→MainWindow选择和现有动画/消息生命周期。AgentVariantPreferences只读写agent-variant.txt中的light/pro，原子替换成功才提交当前选择；失败不改变显示。MainWindow通过明确Select更新偏好，不写组件/Core/撤销栈，也不从聊天记录推导规划器上下文。App注入独立正式/测试数据路径。新角块复用同一ClockGroup和ResetMark清理；忙碌期间不会改变正在运行的动画，旧点击回调仍有代次保护。保留现有WPF窗口内部的视图协作，没有引入全局状态或新网络依赖。结构检查与功能/视觉检查分开记录。

## 后续 DeepSeek 接入

用户明确计划之后购买令牌，本次未把图标切换称为已经生效的实际模型切换。当前真实调用保持Codex配置。未来客户端只发送产品模式light/pro及用户自己的Aurora会话凭据，服务端选择供应商模型、执行用量控制并持有用户购买的DeepSeek密钥；不把供应商令牌打包、保存在客户端偏好或通过响应返回。

2026-10-12核对 [DeepSeek官方模型说明](https://api-docs.deepseek.com/quick_start/pricing/)：预定服务端配对light→`deepseek-flash`、pro→`deepseek-v4-pro`。实际接入时再次核对模型标识。两个模型支持工具调用及Responses API；后续须保留本地桌面工具与审批执行边界，不把普通聊天HTTP回复当成已经完成桌面操作。

接入前需要用户购买令牌、确定自有服务端地址和客户端认证方式，并验证两个模式的真实请求、供应商故障、取消、结果读回和用量控制。上述服务端和真实DeepSeek调用尚未实现/验证。
