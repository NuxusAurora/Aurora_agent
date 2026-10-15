# 对话栏一键批准（2026-10-15）

一键批准从更多功能移入对话输入栏。Pro 在底部左侧显示盾牌胶囊按钮；展开 Light 时位于输入框右侧，收起 Light 时隐藏。显示“开／关”，开启为橙色，支持键盘焦点和禁用状态。保留运行期间开关、风险记录、重大风险单次确认及关闭窗口清理策略；不持久化批准模式。

源码为 MainWindow.xaml、MainWindow.ProLayout.cs、MainWindow.ToolApproval.cs；专项入口仍为 `Aurora.exe --approval-smoke <独立输出目录>`，构建命令见 [审批验证](one-click-approval-verification.md)。本次未发布或替换现用客户端。

Release 构建零警告、零错误；WPF 11 项检查通过：初始关闭、开启与风险记录/草稿保留、Pro 输入栏包含与边界、工具风险记录、执行中关闭、窗口关闭清理、重大风险提示/批准/拒绝/取消。实际渲染检查了 Light 与 Pro 输入栏；完整项目附件布局由并发任务维护，此探针未绑定该项目会话。

解耦复查通过：范围为入口布局、开关处理及 ToolApprovalPolicy 直接调用。策略继续独占状态，界面复用原有切换/风险记录和关闭清理；未修改 Tools、Protocol、Core，未新增持久化、订阅或后台资源。
