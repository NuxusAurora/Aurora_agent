# Mac 制作与验证 · 2026-10-13

## 交付范围

用户最终要求 win/ 与 mac/ 平级、两个独立版本、不需要兼容。Git根目录保留；Windows原项目及生成输出整体移至win/。Mac代码与独立网关位于mac/，没有引用Windows项目或账号数据；生产服务未部署。

Mac包含紧凑聊天、完整记录、light/pro、独立网页账号登录、safeStorage钥匙串加密、组件/模板/撤销、原生图标底栏、Music/Spotify+LRC、Finder位置/显隐及13个具名工具。工具确认展示原话/完整参数；文件工作区可直接执行，外部/终端/网络/桌面均按次确认。权限不足和不支持的控件失败；没有Codex、图像模型、搜索引擎或OS沙箱。

## 已观察到的证据

- `npm test`：30/30通过。整批预检无副作用、组件数量/位置/模板/LRC、外部操作不进入撤销；原子写/备份/损坏原件/加密入口失败；上下文恢复与前置失败不覆盖历史；S256真实HTTP回环回传、错误Host/state/重复参数、零额度结果、取消与端口关闭；有界响应与204退出；工具拒绝/重复/模式/路径/写后读回、公网地址及Mac runner契约；真实子进程退出码/输出/超时。
- `npm run check`：所有JS/CJS源码解析通过。
- 独立 `server/tests/Aurora.MacGatewayChecks`：10/10通过。实际Kestrel health平台、账号会话、模拟供应商Mac系统说明/zsh目录/13工具、真实账本结算、零额度注册/退出及管理员隔离。供应商是本机fixture，不是真实DeepSeek。
- IAB实际网页预览：短条与展开、light/pro、两行输入、输入/档位/账号在忙碌时禁用、记录完整显示及明确fixture失败；聊天以360×440尺寸观察，账号页单独观察。截图位于`artifacts/evidence/chat-pro.png`及`account.png`。菜单/应用图标采用同一Aurora代码几何，1024PNG已目视检查并打入ICNS。浏览器只是renderer证据，不能证明Mac窗口或辅助功能。
- 官方Electron44.7.0的darwin arm64/x64 ZIP经官方SHASUMS256核对；打包脚本检验Mach-O CPU类型、入口源文件、Info.plist、执行权限、framework符号链接及整个ZIP CRC。最终成品和摘要位于`artifacts/`。
- Windows现用PID31920收到正常WM_CLOSE后退出，从新win/artifacts/app/Aurora.exe启动PID29856。迁移基线d650c91隔离构建0警告/0错误；当前并发开发源码尝试构建曾报DesktopCreationProbe尚不存在，未替其他任务修复或声称当前源码全通过。

## 解耦复查

结论：**有保留项**，检查范围为Mac main→domain/gateway/storage/tools/platform及renderer IPC，以及目录迁移的项目引用和Windows基线。

纯domain不导入Electron、fs、网络或进程；按整批结果提交一份desktop.json，UI仅发意图，系统操作不进入组件撤销。gateway只拥有HTTP/授权/工具回路，state和variant按开始快照，context不从UI记录读取；取消/失败不返剩余计划，重复ID在执行前拒绝。storage独立拥有文件/备份/加密入口，失败不发布新状态；取消的登录候选尽力撤销且恢复原连接。tools固定参数/路径确认/公网获取，platform独立runner可替换；每请求结束清空窗口/控件身份，进程组在完成/取消/超时清理。renderer没有Bearer或任意Shell/文件IPC，contextIsolation/sandbox/CSP关闭远程导航。

保留项：JXA窗口和控件身份以观察到的进程/窗口/路径及指纹复验，目标应用是否暴露完整AX行为需Mac实测。main是有意的Electron组合层；应用窗口布局/弹窗取消、钥匙串、进程组后代清理和截图权限只有静态/替换runner证据，不能声称硬件验收通过。

## 尚未验证

没有Mac主机，因此两个包为**待Mac验收的未公证构建**：启动/本机签名、窗口层级和Spaces、菜单图标、钥匙串、VoiceOver、辅助功能/自动化/屏幕录制、Finder图标位置与像素、真实播放器/LRC、原生底栏拖放/图标和完整进程组都需运行检查。没有真实供应商Key和额度，模型端到端未验证。生产Windows服务器保持原样。

安装脚本使用本机ad-hoc签名，不关闭Gatekeeper、不覆盖已有应用。对外分发需用户Developer ID签名与Apple公证。运行和硬件验收命令集中见../RUNBOOK.md。
