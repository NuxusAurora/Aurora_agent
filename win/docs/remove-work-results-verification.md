# 移除任务与成果（2026-10-15）

- 移除更多功能和旧项目菜单中的「任务与成果」、侧栏成果卡片，以及 `WorkWindow.xaml/.cs` 独立窗口。删除打开窗口、导出回调绑定和窗口生命周期清理代码。
- 保留对话、项目、文件生成工具和既有成果数据；不修改 Core、Work、Protocol 或会话存储格式。MainWindow 只保留用于对话标题的工作快照查询。
- 更新菜单及原生窗口探针：断言两个菜单均无该入口，移除已删除窗口的专项UI检查；保留项目开合、选色按钮、原生窗口/托盘、对话和后台文件生成检查。
- 构建零警告/错误；开发 project/work 回归通过。8eddc36正式候选基础native-tools/connection/message、project/work和more-functions菜单/更新回归全部通过，源码已正常推送；菜单与侧栏截图已目检。
- 解耦复查：独立成果界面的构造、事件、窗口大小偏好与导出注入已退出运行调用链；文件生成仍由既有工具/工作模块拥有；没有删除用户目录或旧配置。

- 已更新正式安装并启动：2.0.7+8eddc36d75c57de5bc599b841d1f64213908b886，窗口可见、进程响应及载荷摘要通过，替换前后用户数据摘要一致。受限ACL完整回退备份：C:\Users\jacky\AppData\Local\AuroraDeploymentBackups\client-install-747c3d0ebd9b4fef87aa5454e1046d65。本机持久证据位于win/artifacts/verification/remove-work-results-20261015，含candidate/validated/local-install及全部探针记录。未做服务器发布。
