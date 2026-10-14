# 真实新任务与 Pro 窗口验证（2026-10-14）

左侧“＋ 新任务”现在先由 `IPlanner.BeginTask` 创建并原子保存 `draft` 检查点；第一次提交复用同一任务 ID，旧的未完成任务转为暂停。保存失败时界面不会伪装成已创建。

“创建项目”默认目录为系统“文档”下的 `Aurora/workspace1`。确认时先实际创建目录，成功后才更新项目名称并关闭弹层；测试使用隔离临时目录，没有在验收过程中写入用户文档。

Light/Pro 切换使用两段 760ms 缓动：Light→Pro 先横向伸长，再切为独立原生窗口并纵向展开；Pro→Light 先纵向压平，再挂回 Explorer 桌面层并横向缩短。角块动效延后到旋转之后，快速反向和减少动画路径继续沿用既有生命周期清理。

## 验证

- `ClearDesk.Desktop` Release 隔离构建：0 警告、0 错误。
- `--work-smoke`：44 项通过，覆盖任务立即落盘、首次提交复用 ID、失败不伪造、默认目录、真实目录创建、Pro 独立 HWND、Light 返回桌面层及尺寸恢复。
- `--variant-smoke`：通过 72 帧切换、快速反向、请求打断、减少动画、关闭清理和 Pro 独立窗口状态。
- `Aurora.AgentLoopChecks`：99 项通过。
- 已查看实际 `pro-chat.png`；窗口层级、侧栏、消息区和输入区无新增说明性文案或模板化装饰。

测试证据位于本次临时缓存 `C:/Users/jacky/AppData/Local/Temp/codex-work/aurora/aurora-new-task-button-20261014/`，不属于发布产物。未部署、未替换当前运行中的 Aurora。

## 解耦复查

任务持久化仍由 `TaskJournal` 所有，Planner 只协调会话与任务身份，WPF 只调用接口并展示结果；窗口宿主切换由 `DesktopLayer` 所有，尺寸动画只通过注入回调请求宿主模式，不反向引用任务或网关。未新增循环依赖、第二套任务身份或跨平台引用。
