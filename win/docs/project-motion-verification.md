# 项目开合与 Windows 最小化（2026-10-15）

- `ProjectSidebarView` 为每个项目挂接 `ProjectFolderMotion`，200ms 高度裁剪过渡；快速反向从当前高度接续，完成恢复 Auto 高度；收起过程中禁止内容鼠标命中。重建、卸载及窗口关闭清理动画时钟，减少动画设置下立即完成。
- `Expander.IsExpanded` 与原有折叠集合继续拥有展开状态，会话、草稿、项目存储不依赖动画；仅 WPF 内容变化，不缩放 HWND。
- Pro 保持原生标题栏最小化命令；`NativeWindowTheme` 明确将 `DWMWA_TRANSITIONS_FORCEDISABLED` 设为 false，交给 Windows/DWM，遵循系统动画设置。未增加自绘最小化动画。
- 开发构建零警告/错误；`--project-smoke` 验证中间高度、快速反向、时钟释放、折叠状态重建及多项目会话隔离通过；展开/收起静态截图已目检，未做连续录屏主观动效验收。
- 解耦复查通过：调用链限侧栏呈现、动画生命周期及原生主题；Core/Protocol/会话持久化未变。
- 正式候选专项验证入口：`scripts/validate-project-motion-candidate.ps1`，包含基础 native-tools/connection/message 及 project/work 探针；使用 `scripts/deliver-candidate.ps1 -Action Validate`，验证回执绑定候选摘要。正式安装使用既有 `scripts/install-client-candidate.ps1`。
- 当前候选、原生窗口探针及安装结果待本次最终交付回执补充。
