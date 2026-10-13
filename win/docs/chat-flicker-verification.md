# 聊天栏展开闪烁修复 · 2026-10-12

点击标志展开时，WPF子窗口先同步绘制新尺寸，外层桌面容器随后才移动、调整尺寸和圆角，允许中间画面被显示。原生WM_SIZE探针在修复前记录到：子窗口720×608、下沿1472，外层仍为720×88、下沿952，且重绘未暂停；针对该中间状态的回归按预期失败。

MainWindow现在把目标位置和高度一起交给App注入的DesktopLayer.ResizeAndPlace。平台层用WM_SETREDRAW暂存原有画面，批量完成WPF高度/布局、原生定位和圆角，再恢复重绘并刷新子窗口，不做背景擦除。finally在异常后也恢复重绘，关闭后不操作已销毁的容器。普通组件/底栏的Place路径保持原有行为。标志反向动画在批次开始前捕获当前角度，与保留的画面衔接。

依据：[WPF HwndTarget源码](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/InterOp/HwndTarget.cs)的OnResize会同步完成子窗口呈现；[WM_SETREDRAW](https://learn.microsoft.com/en-us/windows/win32/gdi/wm-setredraw)说明暂停期间旧画面仍保留；[SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos)与[RedrawWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-redrawwindow)提供不重绘定位及显式刷新控制。

## 验证与发布

- 交付源为已完成的63a6c04（聊天记录、Luna、light/pro和上下文/图标）加本次修复，使用独立源副本和Release输出；保留正式ClearDesk.Core.dll后验收。没有编入仍在进行的light/pro切换动画。
- `--message-smoke`通过：16次原生尺寸变化均没有允许重绘的尺寸不一致中间帧；展开首帧底部输入行不移动；连续开合、短/长输入、记录全文、草稿/滚动位置、成功/澄清/失败/取消和思考优先通过。每次点击和无效高度异常后，SysSetRedraw清零且容器可见。
- 同一产物的原有160帧思考动画、恢复、取消/退出和聊天关闭清理通过；`--message-close-smoke`通过同时动画的关闭；`--variant-smoke`通过light/pro、偏好保存/失败/恢复、请求禁用及关闭。RepairChecks的15项替换规划器/图标故障回归通过，实际调用方IntegrationChecks已适配新回调；本次不重新调用真实AI或改变图标。
- 批次初版的一次快速反向检查失败，已保留回执。点击起始角改为在原生同步前捕获，最终交付产物的连续点击与原有动画检查通过；验收没有放宽原来的角度阈值。
- 正常WM_CLOSE关闭正式13696，原子替换Aurora.dll并重启21328；程序集摘要0825A5BD…578A3C8与候选一致，Core摘要544960F8…40FEF0保持。DPI感知读回确认Explorer→DesktopHost→WPF、720×88（192 DPI）、可见及重绘启用。正式入口仍为`artifacts/app/Aurora.exe`。

证据在`artifacts/evidence/chat-flicker/`：baseline中的失败原生轨迹、delivery-message-smoke中的16次轨迹/首帧/聊天和动画回执、delivery-message-close-smoke、delivery-variant-smoke、runtime-package.json及更新前程序集。独立完整候选在`artifacts/chat-flicker-app/`。

实际WPF控件的空记录、长输入和聊天预览已检查，沿用深色表面、系统字体、清楚的层级、固定宽度与输入下沿；没有视觉结构或色板修改。按ios-hig-design的清晰与克制原则、widgetkit的紧凑尺寸/状态和avoid-ai-design的app-component范围复查，没有新模板化装饰。原生时序与控件渲染分别验证；完整桌面真实鼠标点击的逐帧观感仍待用户观察。

## 解耦复查：通过

检查范围为MainWindow.MessageExpansion、App组合回调、DesktopLayer的尺寸/位置/圆角与关闭路径、MessageExpandProbe及RepairChecks直接调用方。显示层拥有开合与目标几何，平台层拥有同步重绘批次；依赖仅由App组合，Core、规划器、聊天内容及持久化不参与重绘控制。

没有新增全局可变状态、时钟、异步回调或反向调用。复用已有容器归属字典，暂停与恢复在同一同步try/finally；关闭仍由既有Closed处理器释放容器，排队刷新仍由显示层中止。失败恢复、关闭、原生轨迹及最终调用链/diff支持本次约定。保留原有WPF/Win32平台依赖和Explorer实现细节限制，不代表其他Windows版本或完整桌面像素已经验收。
