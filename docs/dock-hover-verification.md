# 底栏悬停动画 · 2026-10-12

用户要求鼠标悬停时能明确当前应用。现在图标在 160ms 内平滑放大到 112% 并上移 3 DIP，离开后 180ms 恢复。只改变显示层 RenderTransform；上一轮完整矩形命中区域、点击和拖动入口保持固定。没有增加背景框或应用名称，保留按下时的淡化反馈。Windows 关闭界面动画时直接切换大小和位置，仍有选中反馈。

采用 ios-hig-design 的轻量反馈与稳定目标、widgetkit 的紧凑内容优先，以及 avoid-ai-design 的局部组件调整；保留现有纯图标设计。本次检查实际编译版的透明 WPF 渲染帧，32 和 64 大小的图标清晰、目标突出，放大/上移没有裁切。

验证包基于 `4a23e42a96aa672cd8fa73dc3d6a48e323ee30f7` 加本任务的 DockHost.cs/DockHoverMotion.cs，包含此前已提交的自动审批和深色短条；未包含随后开始的长文字展开。独立 Release 发布退出 0。正式 `artifacts/app` 已替换为此验收包并正常重启，`release.json` 的 DLL 摘要一致，原生显示/输入底栏容器分别为 alpha=255/1，主入口保留不透明容器。后续任务应从最新源码接续构建，不能以早期独立权限 DLL 回退悬停实现。

证据位于 `artifacts/evidence/dock-hover/`：`hover.json`、各尺寸 idle/frame/second/restored PNG、`release.json` 和独立检查源 `check/`。这些是本地忽略产物，不提交生成文件。

- 32/48/64 大小的生产控件鼠标进入/离开事件、48 大小关闭动画偏好，共采样 56 帧；动画有中间值、达到 1.12/-3，无越界或过冲。
- 快速进入再离开从当前值衔接；相邻应用切换只有一个保持选中，旧完成回调不覆盖新目标。首次验收发现新时钟首帧会露出目标值，已修正为以当前值作底值、完成时落到目标并清除时钟。
- 输入 Button 的大小和位置不受动画影响，显示图像边界仍在窗口内。异步图标刷新仅替换 Image，悬停变换保留。
- 移出输入窗口恢复全部图标；布局重渲染和关闭中断旧动画，关闭后输入窗口隐藏。结束时 Scale/Translate 无动画属性，验收没有触发软件启动。
- 验收使用离屏真实 WPF 控件事件及连续 RenderTargetBitmap，不注入系统鼠标、键盘、AI 或 Win+D。离屏空闲时钟会节流，因此切换期间持续渲染后检查终态；系统减少动画应即时恢复，不要求过渡连续。

它证明生产控件反馈和渲染，不等同于桌面上真实指针及颜色键合成的动态截图；此轮桌面悬停观感尚待用户观察。上一轮原生命中/点击/OLE 证据见 [矩形命中验证](dock-hit-verification.md)，本次没有重跑或把它计为新的交互验收。

解耦复查：**通过**，限于 DockWindow → DockHoverMotion 及 DockHost 的渲染、图标加载、拖动和关闭调用链。DockWindow 拥有唯一当前目标，单元 motion 只拥有视觉变换与时钟；系统动画偏好用 Func 替换验证，Core/配置/启动器没有新增依赖。每次切换按代次保护完成回调，重渲染和 Closed Dispose，拖动开始返回空闲；图标异步完成继续遵守原 generation/cancellation。没有新增定时器、全局状态或超出窗口生命周期的事件订阅，DockHost 的取消和成对窗口清理保持原约定。功能通过来自上面的控件验证，解耦结论另来自最终 diff 和实际调用路径检查。

复现先按 [RUNBOOK](../RUNBOOK.md) 发布当前版本，再用本地保留的检查源单独构建运行：

```powershell
rtk proxy dotnet publish artifacts/evidence/dock-hover/check/DockHoverCheck.csproj -c Release --self-contained false --artifacts-path artifacts/evidence/dock-hover/check-build -o artifacts/evidence/dock-hover/check-app --nologo
rtk proxy powershell -NoProfile -Command "Start-Process -FilePath 'artifacts/evidence/dock-hover/check-app/DockHoverCheck.exe' -WindowStyle Hidden -Wait"
```

检查输出在 `artifacts/evidence/dock-hover/evidence/hover.json`，失败为 error.txt。实际使用可按 Win+D 观察底栏，依次悬停图标中心、内部透明处和矩形边缘，再移到外部；目标应放大上移、移开自然恢复，点击与拖动仍使用固定矩形。
