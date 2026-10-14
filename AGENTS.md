# Aurora 工作区规则

通用工作方式、技能、UI 文案、验证及 Git/worktree 流程继承[全局规则](C:/Users/jacky/.codex/AGENTS.md)，已加载时不重复读取。项目只补充以下约束；详细文档按任务读取。

## 项目范围
- 默认只处理 Windows（`win/`），仅用户明确要求时处理 Mac。两目录平级、独立构建/输出/网关数据；Mac 不引用 Windows 源码、程序集或文件数据。2026-10-14用户授权账号/令牌/额度共享：Windows进程单独拥有账号与账本，Mac仅通过受保护回环HTTP契约使用，不共用文件；模型配置复制后独立维护。
- 两平台共享根 [workbook.md](workbook.md)；运行与交接文档按平台维护。

## Windows 发布
- 仅发布到 111.229.103.70，复用 SSH 隧道；5284 为回环入口，不改既有网关业务和 80/443。停止 Windows GitHub Release；源码仍推送 Aurora_agent。
- 候选用独立目录，不覆盖 `win/artifacts/app`、`win/artifacts/exe` 或现用 Aurora.exe；不运行本地 deploy-client.ps1、不替换或重启现用客户端。后续更新推送完成即可，无需额外回传确认；以部署命令成功回执为完成依据，具体见服务器流程。
- 仅用户点击「更多功能→更新」检查、下载及安装；登录不自动更新，未经另行明确要求不代点安装。发布前必读[服务器流程](win/docs/server-release-workflow.md)。

## 项目入口
| 任务 | 文档 |
| --- | --- |
| Windows 开发 | [win/AGENTS.md](win/AGENTS.md) 的领域索引 |
| Mac 开发（仅明确要求） | [mac/AGENTS.md](mac/AGENTS.md) |
| 启动、构建、发布 | [RUNBOOK.md](RUNBOOK.md) 的对应平台入口 |
| 当前状态与接续 | [HANDOFF.md](HANDOFF.md) 的对应平台入口 |
| 旧决策溯源 | [历史索引](docs/agent-guidance/history.md)（非默认读取） |
