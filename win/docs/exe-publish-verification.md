# Aurora 单文件 exe 发布 · 2026-10-13

用户要求把软件做成 exe。本次以 `191ebe7` 的当前桌面源码为基线，新增 `scripts/publish.ps1`，交付 `artifacts/exe/Aurora.exe`。运行与重建命令集中见 [RUNBOOK](../RUNBOOK.md#单文件-exe-发布)。

## 产物

- Windows x64 GUI 可执行文件，Release、自包含 .NET 10 桌面运行时、单文件，未启用程序集裁剪。
- 发布目录仅有 `Aurora.exe`，165881637 字节，约 158.2 MiB。
- SHA256：`A5B6B3E0EE3BBF7EE481E78538A9D80537306E177E396844A886B4FA716EDACB`。
- 内置 Core、GatewayProtocol、Aurora.Tools、WPF 及原生运行库；原生库首次启动解压到临时目录。无需随 exe 复制 DLL 或安装 .NET 桌面运行时。

## 实际验证

发布命令正常结束；没有编译警告/错误。PowerShell 解析为 0 错误，PE 文件检查为 AMD64 / Windows GUI。将成品复制到只含这个 exe 的独立目录，指定不存在的 `DOTNET_ROOT` / `DOTNET_ROOT_X64`，并将运行库解压位置指向任务缓存，依次执行：

- `--native-tools-smoke`：退出 0，27 项通过，真实独立 WPF 窗口/UIA 输入和调用、截图、独立工具进程超时/取消/请求结束清理、确认窗口与正式程序集排除历史 Codex 类型。
- `--connection-smoke`：退出 0，30 项通过，使用替换账号服务验证用户名密码入口、DPAPI、原子发布、错误/晚响应/退出/关闭密码清理。没有生产账号或真实模型调用。
- `--message-smoke`：从 exe 独立目录启动，退出 0，聊天全文/草稿/滚动/取消/关闭通过；93 帧实际原生区域检查通过，原生窗口尺寸保持，展开 8、收起 7 个不同中间高度。

聊天模式的 .NET 宿主日志记录 `Detected Single-File app bundle`、`Using internal fxr`、`Using internal hostpolicy` 及任务目录下的内置运行库解压；实际选择了内置宿主。已经查看成品生成的 WPF 聊天和账号窗口预览。此处的控件渲染和原生检查不等同于其他 Windows 版本或整台桌面逐帧视觉验收。

本机本来装有 .NET；没有另用全新 Windows 虚拟机验收。账号、聊天验收使用独立数据，所有验收进程正常退出，已有 `artifacts/app/Aurora.exe` 的 PID39736 仍运行。本次没有部署网关、配置真实凭据或调用供应商模型；AI 使用仍需登录已配置的网关。

证据保存在 `artifacts/evidence/exe-20261013-7e64/`：`publish.json`、`host-trace.txt`、`native-tools/native-desktop.json`、`account/connection.json`、关闭清理回执以及 `chat/message-expand.json`、原生帧与 PNG。交付和证据由 Git 忽略，源码/说明可重建。

发布后的工作区另有已登记的浏览器账号认证与底栏重影修复任务。此成品对应上面的已验收基线，进行中的改动由各任务使用独立输出；待对应单元验证完成后可用发布脚本重建。

## 解耦复查

**通过，范围为发布脚本 → 既有桌面项目，以及单文件 exe → 既有工具进程入口。** 对照 workbook 中的前置约定检查了最终变更及 App/IsolatedDesktopTools/验收调用方：脚本只拥有发布参数和构建缓存，默认缓存使用唯一目录并在 finally 验证归属后清理；显式缓存由调用者拥有。没有改变项目引用、Core、UI、Gateway 或持久数据契约。工具进程仍经明确命令参数和 JSON 管道使用同一 exe，请求结束、取消和超时清理归既有适配器。实际成品验收支持兼容性结论，结构复查独立于这些功能测试。

必要依赖保留 Windows WPF/UI Automation/Explorer 和临时目录的可写权限，未扩大为架构重构。
