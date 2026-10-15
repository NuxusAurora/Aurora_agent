# 头像与 Pro 图标点击（2026-10-15）

Pro 的账号头像统一放在右上角模式切换旁，宽/窄窗口均使用同一个 AccountMenuView，侧栏不再重复显示头像；账号、额度与设置仍复用原有绑定。

Light 收起高度从 44 增至 52，输入行从 28 增至 36，头像保留完整 34 高度，避免外层裁切。

Pro 点击 Aurora 图标旋转一圈，不改变窗口状态或聊天展开状态。720ms 独立 ProClickRotation 动画可叠加任务思考旋转，完成释放时钟；模式切换及关闭清理，减少动画时不播放。Light 点击仍展开/收起聊天。

入口为 MainWindow.ProjectConversations.cs、MainWindow.MessageExpansion.cs、MainWindow.xaml 及既有高度调用点。候选执行 `Aurora.exe --project-smoke <独立证据目录>`，47 项真实 WPF 检查通过；已目检 Light 完整头像与窄 Pro 右上角布局。直接调用链复查：改动限视图，不改变账号/对话存储/网关依赖；点击动画独占变换与时钟，清理由现有视图生命周期负责。

未部署服务器。origin/main 前次 TLS 失败后的重试授权尚无，不重试推送。
