# Aurora 工作区规则

通用工作方式、技能、UI 文案、验证及 Git/worktree 流程继承[全局规则](C:/Users/jacky/.codex/AGENTS.md)，已加载时不重复读取。项目只补充以下约束；详细文档按任务读取。

## 项目范围
- 默认只处理 Windows（`win/`），仅用户明确要求时处理 Mac。两目录平级、独立构建/输出/网关数据；Mac 不引用 Windows 源码、程序集或文件数据。2026-10-14用户授权账号/令牌/额度共享：Windows进程单独拥有账号与账本，Mac仅通过受保护回环HTTP契约使用，不共用文件；模型配置复制后独立维护。
- 两平台共享根 [workbook.md](workbook.md)；运行与交接文档按平台维护。

## Windows 工作区与合入
- Windows 代码任务默认在本任务独立分支/worktree 修改源码，使用独立输出完成 .NET 完整构建、WPF/单文件候选及相关功能/界面验收，通过后才提交并排队合入 main；不在共享主工作区补修或跑完整验收。纯规则文档按影响检查，用户明确指定工作区时遵从全局例外。
- main 合并锁仅用于合并已验收提交及必要的合并后检查；通过、失败或中断均立即释放。需要修复或耗时复验时回任务 worktree，完成后重新排队。本机安装、用户数据备份、安装备份保留检查、服务器发布及缓存清理在释放 main 锁后，分别使用既有安装/发布等专用锁；不将下方交付授权解释为继续持有合并锁。

## Windows 本机交付
- 用户2026-10-15长期授权：以后客户端修改完成、验证通过并按Git流程并入main后，默认直接更新正式安装目录`C:/Users/jacky/AppData/Local/Programs/Aurora`并启动，无需再次询问退出旧版/本机安装，不再让用户从测试目录运行。用户当次要求不安装/不启动时优先。
- 候选仍在独立目录构建和验证，仅用于内部验收。安装前正常退出精确识别的现用Aurora，保留其他任务进程；备份旧程序和`%LOCALAPPDATA%/ClearDesk`数据到受限ACL目录，核对完整载荷及安装前后数据摘要。只更新程序文件，保留账号、项目、对话、设置、记忆和恢复数据；失败恢复程序，不覆盖或清空用户数据。安装后从正式路径启动并核对版本、进程响应和窗口，不把进程创建成功当作运行验证。
- 用户2026-10-15授权安装备份保留策略：正式本机安装统一使用`win/scripts/install-client-candidate.ps1`，成功后在同一安装锁内校验并只保留最近两份完整可恢复的`AuroraDeploymentBackups/client-install-*`备份；未完成/未知备份不自动删除。备份前检查空间，不足则停止安装。清理只作用于安装备份，不删除`ClearDesk`账号/聊天数据，不清理其他备份类型；入口、验证和本次旧副本清理见[安装备份保留](win/docs/update-pipeline-verification.md#安装备份保留策略2026-10-15)。
- 此授权不扩大服务器发布范围，不改变登录不自动更新的产品行为；未通过验证时不安装，正常退出或备份失败时停止替换并报告原因。

## 服务器登录

- SSH 目标：`ubuntu@111.229.103.70`，端口 `22`；本机私钥：`C:/Users/jacky/.ssh/nuxusaurora.pem`。沿用已有 `known_hosts` 校验，不在文档或仓库中写入私钥内容、密码或令牌。
- 在 PowerShell 中登录：
  ```powershell
  rtk proxy ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=10 -i "$env:USERPROFILE/.ssh/nuxusaurora.pem" -p 22 ubuntu@111.229.103.70
  ```
- 管理网页使用现有回环隧道：在项目根目录运行 `rtk proxy powershell -NoProfile -File .\win\scripts\gateway.ps1 -Action Connect`，然后访问 `http://127.0.0.1:5284/admin/`；脚本核验并复用正确隧道，端口冲突时停止，不结束其他进程。详情见[隧道复用与故障检查](win/docs/gateway-runbook.md#隧道复用与故障检查)。
- 登录不代表发布授权；上传和部署仍遵循[服务器流程](win/docs/server-release-workflow.md)。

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
