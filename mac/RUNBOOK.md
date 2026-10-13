# Aurora Mac 运行手册

## 文件与源码入口

- `app/main.cjs`：组合层、Electron 窗口/菜单、限定 IPC、请求取消、账号候选保存后发布。
- `app/domain.cjs`：纯组件、模板布局、批量预检、LRC 解析；组件事务单文件 `desktop.json`。
- `app/gateway.cjs`：有界 HTTP、Mac 服务身份、S256/随机 IPv4 回环端口登录、最多8轮工具回路。
- `app/storage.cjs`：原子文件与备份、safeStorage 密文、独立规划上下文。
- `app/tools.cjs`：13具名工具、路径规范化、工作区/外部确认、公网文本获取。
- `app/platform.cjs`、`app/native.js`：zsh进程组、固定JXA系统适配、请求内窗口/控件身份。
- `ui/`：系统字体、360×44深色输入、向上展开最多440高、light/pro六边形标志、账号、组件、底栏。
- `server/src/`：本版本独立 .NET 10 网关及协议/纯领域。来自 d650c91 的代码快照，已改为 Mac 系统说明/工具目录、5285及独立数据目录；不自动同步 Windows。

## 客户端

macOS 13+，支持 arm64/x64。应用包位于 `artifacts/`。解压后运行「安装 Aurora.command」，或在 Mac 终端对自己制作的应用做本机签名后打开。分发给其他用户需在 Mac 使用自己的 Developer ID 签名、公证；本机 ad-hoc 签名不能取代公证。首次安全检查按 macOS 正常允许打开流程处理，不关闭 Gatekeeper。

源码开发需要 Node.js 22+：在 `mac/` 执行 `npm ci`、`npm start`。`启动Aurora.command` 是源码启动入口。若运行时下载受网络影响，使用已打包 ZIP；不安装历史工具或更改系统代理。

数据位于 `~/Library/Application Support/AuroraMac/`：`connection.json` 为钥匙串支持的 safeStorage 密文；`desktop.json` 为组件/底栏/模板/本地入口；`chat-history.json` 保存全文；`planner-context.json` 为至多12轮/32768字的独立语义上下文；`preferences.json` 保存 light/pro；`lyrics.json` 保存当前歌曲LRC；`workspace/` 为文件工具工作区；`captures/` 为本机截图。Windows 旧数据不导入。

点击标志展开记录，顶部「账号」填写独立 Mac 服务地址并打开网页。只使用 HTTPS 或本机回环 HTTP。回传只带单次码/state，Bearer 只在 main 保存。关账号窗口/取消/五分钟超时关闭端口，未保存的候选尽力撤销。退出此 Mac 账号不退出浏览器网站。

应用菜单可启用 Music/Spotify 读取、打开工作区、取消请求和退出。工具按次原生确认；所有外部文件、终端、网络、桌面都显示原话和完整参数。辅助功能操作需在系统「隐私与安全性」允许 Aurora 的辅助功能与自动化；截图需屏幕录制。拒绝时报告失败，不尝试另一目标绕过。zsh 不提供 OS 沙箱或提权，取消不回滚已完成效果。Finder显隐会重新加载Finder，不能仅以配置读回证明桌面像素。

## 独立 Mac 网关

需要 .NET 10。`server/start.sh` 默认回环 `127.0.0.1:5285`、数据 `~/.local/share/AuroraMacGateway`；不会连接或覆盖 Windows 服务。先在当前终端设置随机维护密钥，例如 `export AURORA_GATEWAY_ADMIN_KEY="$(openssl rand -base64 32)"`，再 `sh server/start.sh`。供应商 Key 仅在服务端配置，可以安全环境变量 `DEEPSEEK_API_KEY` 或管理员网页输入；客户端没有供应商密钥。

首次管理员设置沿用此独立服务的维护票据流程：`POST /admin/login-ticket`，Authorization 为维护 Bearer，取返回 `ticket` 后打开 `/admin/#setup=<ticket>`，票据30秒内有效。已有管理员后直接在 `/admin/` 用用户名密码登录。具体路由见 `server/src/Aurora.Gateway/AdminSite.cs`。注册账号初始0 Token，管理员调整额度后才可运行付费模型。

部署到单独 Linux 服务时，可执行 `dotnet publish server/src/Aurora.Gateway/Aurora.Gateway.csproj -c Release -r linux-x64 --self-contained true -o artifacts/gateway-linux`。只监听回环并用独立SSH隧道，例 `ssh -N -L 5285:127.0.0.1:5285 <自己的服务器>`；不同HTTPS公开入口须限制管理员路由。生产部署未执行。Windows 的5284服务不支持本客户端的 Mac 服务身份检查。

## 检查与打包

在 `mac/`：`npm test`、`npm run check`。

独立服务检查：`dotnet run --project server/tests/Aurora.MacGatewayChecks.csproj -c Release -- <空的测试目录>`。所有账号和供应商均为隔离 fixture，不能作为真实 DeepSeek 调用证据。

`npm run preview` 在 `http://127.0.0.1:5296/?mode=chat` 提供明确的界面 fixture，`?mode=account` 为账号预览、`?mode=widget` 为时钟预览。不会登录或执行桌面操作。

`npm run package` 需要 Python 3 与 curl；从官方 GitHub 下载锁定 Electron44.7.0，用官方 SHASUMS256核验并生成 arm64/x64 ZIP及各自.sha256。设置 `AURORA_PACKAGE_CACHE` 可指定任务缓存。打包保留Unix权限和框架符号链接，校验Mach-O架构、Info.plist、入口源码和ZIP完整性。

真实Mac验收：解压/本机签名/启动；账号登录、取消与重启恢复；短条/展开/缩小/快速反向/减少动画；时钟/小猫及歌曲暂停/停止/LRC；底栏原生图标/拖入/排序/拖出；工作区写读、外部拒绝、zsh取消进程组；辅助功能先列窗口再检查/设置/调用并重检、过期身份拒绝；截图实际PNG。完成前不能把Windows检查当作该验收。
