# 首次打开的 Light / Pro 说明（2026-10-15）

首次打开显示「认识 Light 和 Pro」，关闭后正常使用。Light 说明日常问答、网页/软件、文件整理和桌面美化；Pro 说明代码、调试、测试、构建和 Office 成果。同步说明切换位置、记录/记忆隔离及账号/额度共用。「更多功能→Light / Pro 区别」可重复查看，不改变当前模式。

`ModeIntroductionPreferences.cs` 仅保存根数据目录下 `mode-introduction-v1.txt`。窗口首次真实渲染后原子写入，后续启动不自动弹出；既有安装无此标记时也展示一次。保存失败给出短状态，下次仍展示；不修改账号、选择偏好或封存恢复内核。App 仅正常启动/重启挂接；所有探针隔离，不写真实用户数据。

源码：`ModeIntroductionWindow.xaml/.cs`、`MainWindow.ModeIntroduction.cs`、App 组合入口及更多功能菜单。界面沿用既有深色、左对齐和字体层级，单一操作；小尺寸可滚动，按钮固定，支持键盘焦点、Enter/Escape 与原生关闭。

验证入口：`Aurora.exe --mode-introduction-smoke <独立输出>`；完整候选使用 `scripts/validate-mode-introduction-candidate.ps1`，包含基础原生工具/连接/消息、模式隔离，以及真实首次启动绑定和菜单重开。开发 Release 构建零错误/零警告，初版说明专项9项通过；默认480×440和最小380×350真实WPF截图已目检，内容正常换行，小窗口滚动保留操作。旧 `StartupMotionProbe` 仍把已改为原生顶层窗口的 Light 当作桌面子窗口，其 `VisibleBounds(...).Value` 空值失败；未扩大修改旧探针，改由本次说明探针直接验收首次绑定、启动动画清理、第二次跳过及真实菜单入口。

解耦复查通过：状态仅在 Desktop 独立偏好内，App 负责组合，MainWindow 拥有模态子窗口并在关闭时释放；没有新增网络、领域层依赖或切换命令。运行中的账号/模式不由说明修改。未发布服务器。

持久交付记录统一放在 `win/artifacts/mode-introduction/`（不提交生成物）：`candidate/candidate.json` 记录源码提交和程序摘要，`candidate/validated.json` 指向实际验证结果，`delivery/` 保留同一已验证载荷，`install/local-install.json` 为实际安装成功回执（仅存在成功回执时才表示已安装）。首次候选的模式隔离5项通过，但验证脚本误查 `checks.json` 导致批准失败；已按现有探针契约改为 `mode-checks.json` / `startup.json`，不修改客户端、不因脚本修正重建EXE。
