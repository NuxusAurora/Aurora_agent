# 项目开合与 Windows 最小化（2026-10-15）

- `ProjectSidebarView` 为每个项目挂接 `ProjectFolderMotion`，200ms 高度裁剪过渡；快速反向从当前高度接续，完成恢复 Auto 高度；收起过程中禁止内容鼠标命中。重建、卸载及窗口关闭清理动画时钟，减少动画设置下立即完成。
- `Expander.IsExpanded` 与原有折叠集合继续拥有展开状态，会话、草稿、项目存储不依赖动画；仅 WPF 内容变化，不缩放 HWND。
- Pro 保持原生标题栏最小化命令；`NativeWindowTheme` 明确将 `DWMWA_TRANSITIONS_FORCEDISABLED` 设为 false，交给 Windows/DWM，遵循系统动画设置。未增加自绘最小化动画。
- 开发构建零警告/错误；`--project-smoke` 验证中间高度、快速反向、时钟释放、折叠状态重建及多项目会话隔离通过；展开/收起静态截图已目检，未做连续录屏主观动效验收。
- 解耦复查通过：调用链限侧栏呈现、动画生命周期及原生主题；Core/Protocol/会话持久化未变。
- 正式候选专项验证入口：`scripts/validate-project-motion-candidate.ps1`，包含基础 native-tools/connection/message 及 project/work 探针；使用 `scripts/deliver-candidate.ps1 -Action Validate`，验证回执绑定候选摘要。正式安装使用既有 `scripts/install-client-candidate.ps1`。
- 初次正式候选在 `3eb8ad9` 上基础三项、project/work 全部通过，已正常推送。原生最小化探针验证系统最小化及还原，且可见阶段没有窗口缩小为窄条；最大化、托盘恢复均通过。
- 用户最终要求右下按钮跟随个性化颜色：28px圆形背景动态引用 `AgentAccent`，箭头/停止方块使用既有 `UserBubbleInk` 对比色（默认浅色背景用黑色，其余选色用白色）；焦点/悬停/按下反馈不覆盖选色。停止复用当前会话取消命令，保存并恢复未发送草稿，不停止其他对话；请求完成或切换会话刷新图标。
- `1539888` 最终正式候选基础 native-tools/connection/message 及 project/work 全部通过；绿、紫、默认白的实时切色、运行/停止状态及草稿保留通过，静态按钮截图已目检。源码已正常推送。
- 已安装并启动正式路径 `C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，版本 `2.0.7+1539888`；进程响应、可见窗口及载荷摘要核验通过，替换前后用户数据摘要一致。受限ACL完整程序/数据备份位于 `%LOCALAPPDATA%/AuroraDeploymentBackups/client-install-10ad12f7a80342f7bf15008b067f2d65`，保留供回退。
- 本机持久证据：`win/artifacts/verification/project-motion-20261015/`，含 candidate/validated/local-install 回执、各项探针记录及截图；安装耗时约60秒，数据备份一次成功。未做服务器发布。
- 最终解耦复查通过：按钮只读取既有用户颜色与当前会话状态，停止复用既有取消/草稿保存契约；未改变其他会话或账号数据结构。
