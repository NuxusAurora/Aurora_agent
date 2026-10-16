# Windows 标准安装包（2026-10-14）

## 最新本地交付：2.0.9（2026-10-16）

标准安装包：`artifacts/installer-20261016/release/Aurora-Setup-2.0.9-win-x64.exe`，285,285,407字节，SHA-256 `B287E6123F309DB29004C7A24565CD997CDB3AE86E2729A226284F9B3BC8F83D`。载荷来自最新main源码`711e860`的已验证自包含客户端，SHA-256 `334EE4543E20D297B61323C5486119013EE3FABF72EA25C937CBF1A6B36B8F8A`；封装前重新核对当前输入摘要及载荷摘要一致，复用该载荷，不重复编译。使用既有Inno Setup 6.7.3及原样`installer/Aurora.iss`，包含Microsoft有效签名的WebView2 x64完整离线安装器；未修改客户端、安装器或项目测试源码。

本机独立测试身份验证40项通过：首次安装真实1.0.2载荷、升级至2.0.9（不指定DIR沿用旧路径）、同版重装、卸载、应用文件摘要、版本登记、快捷方式及六类外置模拟用户数据保留。安装后的菜单/更新语义探针36项通过。正式安装目录及原app/exe三个基线文件摘要均保持不变；测试应用和注册项已正常卸载。

首次使用旧`--more-functions-smoke`的真实鼠标循环在`real mouse opens menu cycle 0`失败，记录保留于`artifacts/installer-20261016/evidence/validation/`，该断言未计为通过。为限定本次打包范围，证据目录中的临时测试脚本仅将已存在的入口改为`--update-smoke`，执行同一菜单/更新语义检查而跳过真实鼠标循环，然后完整重跑安装器40项流程；最终记录在`evidence/validation-final/`，改动及原脚本摘要在`evidence/test-adaptation.json`。这不是物理鼠标交互补验，也未重新验证全新系统缺WebView2时的离线补装；下文2026-10-14沙盒结果属于历史验证。

公共交付包使用正式Aurora身份；安装/升级/卸载验证包由同一未改安装定义生成，仅采用既有`TestIdentity`隔离AppId、名称和互斥量，未覆盖正式客户端。包及来源/工具/摘要回执在`artifacts/installer-20261016/evidence/package.json`及`tools.json`。临时编译器已正常卸载，测试专属缓存已清理，交付包与必要证据保留。安装包未签名，未声称SmartScreen信誉验收。

网页现有`/downloads/aurora/windows`入口仍按当前更新版本返回`Aurora-win-x64.exe`单文件客户端，本次未上传标准Setup包或修改网页入口、服务器更新清单。用户自行下载/安装本地Setup包；本次仅交付安装包位置。以下为1.0.5历史记录。

交付：`artifacts/installer-20261014/release/Aurora-Setup-1.0.5-win-x64.exe`，272628436 字节。用户级 Windows 10 19041 / Windows 11 x64 安装，默认 `%LOCALAPPDATA%/Programs/Aurora`，可选目录、开始菜单及可选桌面快捷方式、Windows 应用卸载登记。安装完成默认不启动。安装与卸载不自动关闭现用 Aurora，运行互斥量存在时要求退出。

包内含自包含 .NET 10 客户端和 Microsoft 签名的 WebView2 Evergreen x64 离线安装程序。已有运行时跳过补装；缺少时在复制 Aurora 前安装并再次检查。运行时为共享依赖，卸载 Aurora 不移除 WebView2。客户端功能仍需网络服务。

## 数据与更新边界

安装器只写应用目录、快捷方式、当前用户卸载登记，不访问 `%LOCALAPPDATA%/ClearDesk`，无数据迁移、删除或 `[UninstallDelete]`。账号、偏好、聊天、记忆、恢复记录继续由客户端拥有；卸载保留这些数据。现有「更多功能→更新」继续替换安装目录中的 Aurora.exe；用户级目录可写。更新器保留的 `Aurora.previous-*.exe` 不在安装器文件清单内，卸载后可能留在安装目录，作为回退文件保留。

解耦复查通过：范围为 `installer/Aurora.iss`、`scripts/build-installer.ps1`、`tests/InstallerChecks.ps1` 与既有客户端更新/数据入口。安装器不修改客户端源码、网关或 Recovery 内核；构建器接受显式编译器、载荷、运行时及输出路径，校验运行时 Microsoft 签名；测试身份仅改变 AppId、名称和互斥量，不改变安装/卸载代码。失败路径不启动 Aurora。

## 实际验证

`artifacts/installer-20261014/evidence-pass/` 保存安装、升级、重装、卸载日志及 `checks.json`：40 项通过。测试用独立 AppId、快捷方式、卸载键及任务缓存目录；旧载荷为真实 1.0.2，新载荷为真实 1.0.5，升级省略 `/DIR` 验证沿用既有路径。校验安装文件摘要、卸载版本、快捷方式目标、重装、程序/登记/快捷方式删除。外置测试数据六类文件在每阶段保持摘要一致，不复制真实凭据。

已安装客户端通过 `--more-functions-smoke` 专项，证据 `client-smoke/checks.json` 及截图；涵盖菜单、更新清单、完整包下载/校验及失败/取消契约。不是生产账号实际登录或生产更新安装验收。

现用 `artifacts/app`、`artifacts/exe` 的 1.0.2 摘要保持。开始时实际运行的 `artifacts/more-functions/exe/Aurora.exe` 在本任务期间发生外部更新，1.0.2 → 1.0.5，现有更新回执 UTC 2026-10-14T08:13:19 指向该目录；本任务未调用更新安装助手、未写该目录、未恢复或重启现用版本。事实见 `existing-version-observations.json`。进程状态独立记录，不将外部变化当作安装器验证通过证据。

安装向导与缺 WebView2 的隔离系统补验已完成，见下一节。安装包未代码签名，不声称通过 SmartScreen 信誉验证。当前安装器使用英文标准向导。未上传服务器或发布。

## Windows Sandbox 补验（2026-10-14）

验证同一交付安装包，SHA-256 `D7ED8AAEFF9F206674B3C57D6C2F77D1CFC13870CB0E6AAB83D41CE95FD9C0B5`，未重建或替换宿主客户端。证据集中在 `artifacts/installer-20261014/sandbox-evidence/`。

- 全新 Windows Sandbox：Windows 11 26100，WDAGUtilityAccount；初始没有有效 WebView2 运行时登记，网络适配器为空。宿主只映射本任务只读输入及可写证据目录，不映射账号或用户数据。`initial-system.json` 与 `wizard-ready.json` 记录初始状态。
- 向导实际显示与操作通过：目录页、快捷方式页、安装确认页及完成页文字/按钮可见且无截断；Back/Next 保留目录和快捷方式勾选。桌面快捷方式默认不选；勾选后创建 Aurora 图标。完成页启动选项默认不选，Finish 后没有启动 Aurora。六张 `wizard-*.jpg` 保存目录、选项、确认、完成及取消画面；本轮采用 computer-use 技能操作标准 Windows 控件，不修改 UI 源码。
- 离线补装通过：实际提取包内 `WebView2-x64.exe`，安装 WebView2 155.0.4283.45 后完成 Aurora 安装。`runtime-after-install.json`、运行时目录证据与 `wizard-install.log` 记录实际结果。未启用网络或安装额外宿主运行时。
- 全新系统脚本 23 项通过：安装、默认不启动、六类外置数据保留、自包含客户端专项、已有运行时下重装、卸载保留数据及共享 WebView2。`result.json`、`checks.json` 及三个安装/卸载日志为回执；安装后的 `client-smoke/checks.json` 含 34 项客户端检查。
- 实际 WebView2 加载通过：交付版 `--desktop-create-smoke` 串行完成八项真实浏览器断言，保存 `webview-smoke/custom-widget.png` 与 `custom-widget-dark.png`；实际画面已检查。包括 HTML 加载、JavaScript 点击、宿主接口禁用、文件/网络限制、状态恢复和深色更新。现有完整桌面探针随后在公网壁纸搜索断言退出（断网导致），`error.txt` 保留原错误；仅将已完成的八项浏览器断言计为通过，不称整个桌面探针通过。`webview-result.json` 明确记录这一边界。
- 安装前取消通过：向导取消确认后退出码为 2，无应用文件和卸载登记，原测试数据摘要保留。`cancel-result.json` 与 `wizard-cancel.log` 为回执。
- 宿主保持：`host-file-baseline.json` 与 `host-file-after.json` 核对 app、exe、more-functions 三处现用程序摘要全部不变；本轮没有调用现用客户端更新器、安装、替换或重启现用版本。沙盒与任务缓存在保存证据后清理。

复验脚本：`tests/InstallerSandboxChecks.ps1` 在 WDAGUtilityAccount 中运行，输入固定 `C:\InstallerInput`，证据固定 `C:\Evidence`。将交付安装包和测试脚本映射为只读输入，证据目录单独映射可写，沙盒关闭网络。用 Windows Sandbox 官方 `wsb start --config <XML>` / `wsb connect` 建立客体，再只调用一次 `wsb exec ... -r ExistingLogin` 执行脚本，观察向导并完成。完成页点击 Finish 前，执行 `tests/InstallerSandboxWebViewChecks.ps1` 进行真实 WebView2 验证；主脚本结束卸载后，执行 `tests/InstallerWizardCancelChecks.ps1` 并操作 Cancel 确认。所有脚本拒绝宿主用户名/非沙盒路径。

解耦补充复查通过：仅新增沙盒验收脚本与更新证据说明；安装器、客户端、更新协议及数据契约均未修改。沙盒负责测试依赖和应用的生命周期，宿主仅拥有只读输入、证据与可回收缓存；失败不会触及现用程序。范围限本次测试调用链。

测试环境说明：第一次 `.wsb` 启动回执延迟后额外调用 exec，造成两个向导争用日志；该实例整体关闭，重新通过 CLI 创建无自动 LogonCommand 的单实例沙盒后通过。这个环境启动问题未修改交付安装器。

## 复建

先运行 `scripts/publish.ps1 -OutputDirectory <独立载荷目录> -ArtifactsPath <独立缓存>`，不要省略输出参数。安装 Inno Setup 6.7.3 或兼容编译器，并从 Microsoft 官方下载 WebView2 Evergreen x64 离线安装程序，调用：

```powershell
rtk proxy pwsh -NoProfile -File win/scripts/build-installer.ps1 -Compiler <ISCC.exe> -PayloadDirectory <载荷目录> -RuntimeInstaller <WebView2-x64.exe> -OutputDirectory <独立安装包目录>
```

分别为真实旧版/新版载荷加 `-TestIdentity` 构建验证包。`tests/InstallerChecks.ps1` 参数包括旧/新验证包、旧/新载荷、任务专属 TestRoot、EvidenceDirectory、Baseline JSON（Path、Sha256、Version）。测试目录限定 `codex-work/aurora-installer-20261014/` 下；发现已有测试卸载登记拒绝覆盖，先调查/正常卸载。安装包及载荷属于本地生成物，不进 Git。

工具依据：[Inno Setup 用户级安装](https://jrsoftware.org/ishelp/topic_setup_privilegesrequired.htm)、[应用互斥量](https://jrsoftware.org/ishelp/topic_setup_appmutex.htm)、[Microsoft WebView2 分发](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)。

## 中文登录修复版服务器交付（2026-10-16）
2.0.10包含7ce3bc0中文空间昵称修复；客户端在线更新继续使用Aurora-win-x64.exe，门户/downloads/aurora/windows改为同一latest版本目录下的Aurora-Setup-<版本>-win-x64.exe标准安装器。登录要求、下载统计及其他下载入口保持；缺安装器返回503，拒绝无效版本路径。patch_admin同步当前下载返回值，避免后续重建丢失统计。

新增server/portal-sso/deploy_windows_installer.py：在隔离门户源码/迁移/临时数据库中验证后，持有既有服务器发布锁，核对原线上源码摘要与已发布客户端版本，验证Setup摘要并复制，定点修改下载端点，重启门户并检查ready和匿名401。保留受限程序源码备份；失败恢复源码和移除本任务Setup，不还原或覆盖账号业务数据。它保留服务器现有管理统计扩展，不用旧模块覆盖线上文件。

源代码/包/验证/发布回执统一保存在artifacts/chinese-login-release-20261016/；标准安装器位于release/，在线更新上传包位于upload/，服务器结果以release-receipt.log与installer-deploy.log为准。部署前75项门户隔离回归通过；安装器及最终main候选验收以evidence/对应回执为准。此次只更新服务器，不替换或重启本机正式客户端。

解耦复查：网页标准安装器与客户端更新EXE各走原有独立入口，未修改更新解析器或身份权限；服务器只定点修改下载映射，采用已有发布锁及备份回滚。实际生产账号授权下载由用户操作，不将匿名401或夹具下载当作生产账号下载验收。
