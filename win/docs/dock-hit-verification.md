# 底栏矩形命中 · 2026-10-12

每个应用的鼠标区域覆盖现有单元矩形：图标宽度 + 20、高度 + 16（WPF DIP），包含图标内部透明处和四周留白。图标尺寸及间距保留，底栏外侧 12 DIP 空白仍穿透桌面。

## 原因与边界

此前 WPF 按钮虽有透明矩形背景，但外层原生容器采用颜色键透明；Windows 对颜色键像素直接穿透，因此线条图标仅笔画接受鼠标。依据 [Microsoft layered windows](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#layered-windows)。基线探针在 B 站 32 DIP 图标的 (1.5,1.5) 空白角落明确失败。

DockWindow 将纯图标显示与矩形输入分为成对窗口。显示容器保留颜色键并设置 WS_EX_TRANSPARENT；输入容器绘制无圆角的实心单元，以 alpha=1/255 的最小非零值接收输入，栏外仍使用颜色键穿透。此最小 alpha 可能产生约一个色阶的背景混合；不会绘制可见背景框或名称。点击/拖动只从输入窗口发出原有 DockIntent。

DockHost 同步定位两层，避让时排除自己的两层；关闭、空底栏和创建异常一起关闭两窗口/容器。图标加载代次及取消清理沿用，Core、配置、目录、启动器及 AI 动作契约不变。DesktopLayer 的新参数默认 alpha=255、鼠标不穿透，主入口及其他组件继续使用原有合成。

## 实际验证

证据：`artifacts/evidence/dock-hit-rect/`。复现命令及入口见 [RUNBOOK](../RUNBOOK.md)。

| 检查 | 结果 |
| --- | --- |
| 故障基线 | baseline/error.txt：图标矩形空白角落原生命中失败 |
| Release | 构建成功，0 警告/0 错误；输出 Aurora.exe |
| Core | 88 项通过 |
| 原生区域 | 32/48/64 三种大小，3 个应用 × 9 个中心/边缘/角落采样，共 81 点 WindowFromPoint 均命中输入 HWND；WPF 命中进一步落到对应按钮 |
| 鼠标 | 9 次从透明角落发起的真实 SendInput 点击，录制启动器收到正确 ID；3 次真实 OLE 拖拽排序成功 |
| 边界与清理 | 外侧空白穿透，栏内松手/Esc 取消契约保留，拖出移除契约成功；关闭/再创建/Dispose 释放两容器 |
| 合成 | 输入原生 alpha=1、颜色键不变；显示层 WS_EX_TRANSPARENT；主入口原生检查仍为不透明 |
| 视觉 | 已查看实际 Win+D 后截取的 icons-32-desktop.png / icons-64-desktop.png，以及透明内容预览；只有原有图标，未增加背景板、名称或设置入口 |

测试使用独立配置、录制启动器及自身单实例身份，位于屏幕上半区以避开正在运行的正式底栏。测试临时 Win+D、鼠标位置和按键状态在 finally 恢复；不调用 AI、不启动实际软件、不改桌面文件。真实排序已验收；取消/拖出用生产 FinishDrag 契约检查，未模拟真实 Esc 或拖到桌面松手。

正式输出已更新并通过 WM_CLOSE 正常关闭旧实例后重新打开。最终包以 `f0daf73` 加本任务源文件独立构建，排除并行中的 AI 权限/深色输入框改动；`release.json` 保存正式 DLL hash、进程及两个底栏容器（输入 alpha=1，显示 alpha=255）。`source-release.json` 保存构建基线及任务文件摘要。上述完整原生通过回执为 `release-final/dock-hit.json`，截图为 `isolated-final/`；产品底栏代码此后未改变，仅为探针增加等待与故障上下文。最后重新运行完整探针时，Win+D 前置条件两次不成立，一次鼠标路由检查中断，未宣称这一轮完整通过；这些回执同样保存，正式进程的双容器及发布文件一致性另行确认。

## 解耦复查

结论：**通过**，限于本次 DockWindow/Host → DockIntent → DockInteractions、App 组合与 DesktopLayer 可选合成参数。复查实际 diff、受影响调用方、占用区域、图标回写及关闭/异常路径：UI 不写领域或配置状态，外观事务和启动器责任不变；两层生命周期归同一个底栏实例，无循环依赖或新全局状态。旧交互探针改为读取输入窗口中的按钮，显示探针仍只渲染图标层。

保留项：原生透明行为依赖本机 Windows 桌面合成；其他 Windows 版本、非当前 DPI 和显示器热切换尚未验证。最小非零 alpha 是透明像素可接收 Windows 输入所需的本机实现选择。
