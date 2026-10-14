# Windows 标准安装包（2026-10-14）

交付：`artifacts/installer-20261014/release/Aurora-Setup-1.0.5-win-x64.exe`，272628436 字节。用户级 Windows 10 19041 / Windows 11 x64 安装，默认 `%LOCALAPPDATA%/Programs/Aurora`，可选目录、开始菜单及可选桌面快捷方式、Windows 应用卸载登记。安装完成默认不启动。安装与卸载不自动关闭现用 Aurora，运行互斥量存在时要求退出。

包内含自包含 .NET 10 客户端和 Microsoft 签名的 WebView2 Evergreen x64 离线安装程序。已有运行时跳过补装；缺少时在复制 Aurora 前安装并再次检查。运行时为共享依赖，卸载 Aurora 不移除 WebView2。客户端功能仍需网络服务。

## 数据与更新边界

安装器只写应用目录、快捷方式、当前用户卸载登记，不访问 `%LOCALAPPDATA%/ClearDesk`，无数据迁移、删除或 `[UninstallDelete]`。账号、偏好、聊天、记忆、恢复记录继续由客户端拥有；卸载保留这些数据。现有「更多功能→更新」继续替换安装目录中的 Aurora.exe；用户级目录可写。更新器保留的 `Aurora.previous-*.exe` 不在安装器文件清单内，卸载后可能留在安装目录，作为回退文件保留。

解耦复查通过：范围为 `installer/Aurora.iss`、`scripts/build-installer.ps1`、`tests/InstallerChecks.ps1` 与既有客户端更新/数据入口。安装器不修改客户端源码、网关或 Recovery 内核；构建器接受显式编译器、载荷、运行时及输出路径，校验运行时 Microsoft 签名；测试身份仅改变 AppId、名称和互斥量，不改变安装/卸载代码。失败路径不启动 Aurora。

## 实际验证

`artifacts/installer-20261014/evidence-pass/` 保存安装、升级、重装、卸载日志及 `checks.json`：40 项通过。测试用独立 AppId、快捷方式、卸载键及任务缓存目录；旧载荷为真实 1.0.2，新载荷为真实 1.0.5，升级省略 `/DIR` 验证沿用既有路径。校验安装文件摘要、卸载版本、快捷方式目标、重装、程序/登记/快捷方式删除。外置测试数据六类文件在每阶段保持摘要一致，不复制真实凭据。

已安装客户端通过 `--more-functions-smoke` 专项，证据 `client-smoke/checks.json` 及截图；涵盖菜单、更新清单、完整包下载/校验及失败/取消契约。不是生产账号实际登录或生产更新安装验收。

现用 `artifacts/app`、`artifacts/exe` 的 1.0.2 摘要保持。开始时实际运行的 `artifacts/more-functions/exe/Aurora.exe` 在本任务期间发生外部更新，1.0.2 → 1.0.5，现有更新回执 UTC 2026-10-14T08:13:19 指向该目录；本任务未调用更新安装助手、未写该目录、未恢复或重启现用版本。事实见 `existing-version-observations.json`。进程状态独立记录，不将外部变化当作安装器验证通过证据。

限制：安装向导视觉未人工验收；本机已有 WebView2，缺运行时分支未在全新系统实际执行。安装包未代码签名，不声称通过 SmartScreen 信誉验证。当前安装器使用英文标准向导。未上传服务器或发布。

## 复建

先运行 `scripts/publish.ps1 -OutputDirectory <独立载荷目录> -ArtifactsPath <独立缓存>`，不要省略输出参数。安装 Inno Setup 6.7.3 或兼容编译器，并从 Microsoft 官方下载 WebView2 Evergreen x64 离线安装程序，调用：

```powershell
rtk proxy pwsh -NoProfile -File win/scripts/build-installer.ps1 -Compiler <ISCC.exe> -PayloadDirectory <载荷目录> -RuntimeInstaller <WebView2-x64.exe> -OutputDirectory <独立安装包目录>
```

分别为真实旧版/新版载荷加 `-TestIdentity` 构建验证包。`tests/InstallerChecks.ps1` 参数包括旧/新验证包、旧/新载荷、任务专属 TestRoot、EvidenceDirectory、Baseline JSON（Path、Sha256、Version）。测试目录限定 `codex-work/aurora-installer-20261014/` 下；发现已有测试卸载登记拒绝覆盖，先调查/正常卸载。安装包及载荷属于本地生成物，不进 Git。

工具依据：[Inno Setup 用户级安装](https://jrsoftware.org/ishelp/topic_setup_privilegesrequired.htm)、[应用互斥量](https://jrsoftware.org/ishelp/topic_setup_appmutex.htm)、[Microsoft WebView2 分发](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)。
