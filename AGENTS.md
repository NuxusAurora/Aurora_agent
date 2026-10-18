# Aurora 工作区规则

通用工作方式、技能、UI 文案、验证及 Git/worktree 流程继承[全局规则](C:/Users/jacky/.codex/AGENTS.md)，已加载时不重复读取。项目只补充以下约束；详细文档按任务读取。

## 项目范围
- 默认只处理 Windows（`win/`），仅用户明确要求时处理 Mac。两目录平级、独立构建/输出/网关数据；Mac 不引用 Windows 源码、程序集或文件数据。2026-10-14用户授权账号/令牌/额度共享：Windows进程单独拥有账号与账本，Mac仅通过受保护回环HTTP契约使用，不共用文件；模型配置复制后独立维护。
- 两平台共享根 [workbook.md](workbook.md)；运行与交接文档按平台维护。

## Windows 本机交付
- 用户2026-10-15长期授权：以后客户端修改完成、验证通过并按Git流程并入main后，默认直接更新正式安装目录`C:/Users/jacky/AppData/Local/Programs/Aurora`并启动，无需再次询问退出旧版/本机安装，不再让用户从测试目录运行。用户当次要求不安装/不启动时优先。
- 候选仍在独立目录构建和验证，仅用于内部验收。安装前正常退出精确识别的现用Aurora，保留其他任务进程；备份旧程序和`%LOCALAPPDATA%/ClearDesk`数据到受限ACL目录，核对完整载荷及安装前后数据摘要。只更新程序文件，保留账号、项目、对话、设置、记忆和恢复数据；失败恢复程序，不覆盖或清空用户数据。安装后从正式路径启动并核对版本、进程响应和窗口，不把进程创建成功当作运行验证。
- 用户2026-10-15授权安装备份保留策略：正式本机安装统一使用`win/scripts/install-client-candidate.ps1`，成功后在同一安装锁内校验并只保留最近两份完整可恢复的`AuroraDeploymentBackups/client-install-*`备份；未完成/未知备份不自动删除。备份前检查空间，不足则停止安装。清理只作用于安装备份，不删除`ClearDesk`账号/聊天数据，不清理其他备份类型；入口、验证和本次旧副本清理见[安装备份保留](win/docs/update-pipeline-verification.md#安装备份保留策略2026-10-15)。
- 此授权不扩大服务器发布范围，不改变登录不自动更新的产品行为；未通过验证时不安装，正常退出或备份失败时停止替换并报告原因。

## Windows 发布
- 仅发布到 111.229.103.70，复用 SSH 隧道；5284 为回环入口，不改既有网关业务和 80/443。停止 Windows GitHub Release；源码仍推送 Aurora_agent。
- 服务器候选用独立目录，不覆盖 `win/artifacts/app`、`win/artifacts/exe`，不运行本地 deploy-client.ps1。服务器发布本身不替换或重启本机客户端；开发完成后的本机安装遵循上节。后续更新推送完成即可，无需额外回传确认；以部署命令成功回执为完成依据，具体见服务器流程。
- 用户2026-10-18授权启动后及运行期间静默检查公开版本元数据；发现新版时头像右侧显示下载按钮，用户点击一次才下载、校验、安装并重启，保留「更多功能→更新」入口。登录不自动下载或安装，不代点产品更新安装。本机开发交付按上节直接安装已验证载荷。发布前必读[服务器流程](win/docs/server-release-workflow.md)。

## 项目入口
| 任务 | 文档 |
| --- | --- |
| Windows 开发 | [win/AGENTS.md](win/AGENTS.md) 的领域索引 |
| Mac 开发（仅明确要求） | [mac/AGENTS.md](mac/AGENTS.md) |
| 启动、构建、发布 | [RUNBOOK.md](RUNBOOK.md) 的对应平台入口 |
| 当前状态与接续 | [HANDOFF.md](HANDOFF.md) 的对应平台入口 |
| 旧决策溯源 | [历史索引](docs/agent-guidance/history.md)（非默认读取） |
