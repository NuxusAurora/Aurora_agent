# 首次打开的 Light / Pro 说明（2026-10-15）

首次打开显示「认识 Light 和 Pro」，关闭后正常使用。Light 说明日常问答、网页/软件、文件整理和桌面美化；Pro 说明代码、调试、测试、构建和 Office 成果。同步说明切换位置、记录/记忆隔离及账号/额度共用。「更多功能→Light / Pro 区别」可重复查看，不改变当前模式。

`ModeIntroductionPreferences.cs` 仅保存根数据目录下 `mode-introduction-v1.txt`。窗口首次真实渲染后原子写入，后续启动不自动弹出；既有安装无此标记时也展示一次。保存失败给出短状态，下次仍展示；不修改账号、选择偏好或封存恢复内核。App 仅正常启动/重启挂接；所有探针隔离，不写真实用户数据。

源码：`ModeIntroductionWindow.xaml/.cs`、`MainWindow.ModeIntroduction.cs`、App 组合入口及更多功能菜单。界面沿用既有深色、左对齐和字体层级，单一操作；小尺寸可滚动，按钮固定，支持键盘焦点、Enter/Escape 与原生关闭。

验证入口：`Aurora.exe --mode-introduction-smoke <独立输出>`；完整候选使用 `scripts/validate-mode-introduction-candidate.ps1`，包含基础原生工具/连接/消息、模式隔离，以及真实首次启动绑定和菜单重开。开发 Release 构建零错误/零警告，初版说明专项9项通过；默认480×440和最小380×350真实WPF截图已目检，内容正常换行，小窗口滚动保留操作。旧 `StartupMotionProbe` 仍把已改为原生顶层窗口的 Light 当作桌面子窗口，其 `VisibleBounds(...).Value` 空值失败；未扩大修改旧探针，改由本次说明探针直接验收首次绑定、启动动画清理、第二次跳过及真实菜单入口。

解耦复查通过：状态仅在 Desktop 独立偏好内，App 负责组合，MainWindow 拥有模态子窗口并在关闭时释放；没有新增网络、领域层依赖或切换命令。运行中的账号/模式不由说明修改。服务器发布结果见下节。

持久交付记录统一放在 `win/artifacts/mode-introduction/`（不提交生成物）：`candidate/candidate.json` 记录源码提交和程序摘要，`candidate/validated.json` 指向实际验证结果，`delivery/` 保留同一已验证载荷，`install/local-install.json` 为实际安装成功回执（仅存在成功回执时才表示已安装）。首次候选的模式隔离5项通过，但验证脚本误查 `checks.json` 导致批准失败；已按现有探针契约改为 `mode-checks.json` / `startup.json`，不修改客户端、不因脚本修正重建EXE。

## 2.0.7 服务器发布（2026-10-15）

用户要求将说明版本同步服务器。服务器原2.0.6不含说明，按不可覆盖发布约定递增为2.0.7；最终源码`b4692f08f6fd57e19d7347e6f8e054dec4fd3f72`已并入main并正常推送，从固定提交的独立干净clone构建、验证及复制同一EXE交付。

最终候选首次说明12项、模式隔离5项、原生工具/连接/消息基础回归、更新协议59项及更新WPF/HTTP/下载/取消回归通过。完整包216848047字节，SHA-256 `99cb4237ad6b1edf7d71c423056934c351b4c13a34c9bce40ae4b657ccb5046b`；针对服务器旧2.0.6生成749316字节差分包（约0.35%），已重建并核对完整摘要。

发布专项发现并修正测试清单缺少新增菜单项；当前环境系统鼠标定位失败，保留原`--more-functions-smoke`真实鼠标路径，新增`--update-smoke`只运行同一探针的菜单/WPF/更新/下载契约。原生工具验收曾出现额外键盘字符，测试输入框改为屏蔽物理键盘，真实UIA读写与精确断言保持；最终候选回归通过。未将未运行的真实鼠标循环计为通过。

仅调用一次固定Windows部署入口，回执`published_version=2.0.7`、网关业务二进制/其他Nginx配置/网关数据摘要保持。清理回执`verified`，保留2.0.6/2.0.7，删除2.0.1。受保护备份`/var/backups/aurora-updates/aurora-client-update-2-0-7-mode-introduction-20261015-bd600b5b7338416998417a742814b827`。

网站现有`/downloads/aurora/windows`按服务器`latest.json`选择完整EXE，发布新清单即切换新用户下载，无需修改门户或网站。公网完整包为`https://nuxusaurora.cn/updates/windows/2.0.7/Aurora-win-x64.exe`；首次启动在客户端本地无说明标记时展示。未代用户执行生产更新安装，也未因服务器发布重启本机客户端。

持久证据：`win/artifacts/client-updates/2-0-7-mode-introduction/`，其中`exe-final/validated.json`指向实际成功验收，`delivery/`为同一已验证载荷，`upload/latest.json`为发布清单，`publication.json`及`deploy.stdout.log`为成功回执。失败候选证据保留，与最终批准分开。

发布解耦复查通过：正常启动/说明/账号契约未变，只有版本与明确隔离的测试入口调整；更新发布复用固定静态包及原子清单，网站仅消费既有版本查询。没有新增业务、账号或跨平台依赖。
