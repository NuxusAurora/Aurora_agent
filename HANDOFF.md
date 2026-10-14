# Handoff

## Completed
- 2026-10-14 Windows 管理员多模型配置源码及生产部署完成，验证与回退条件见 [Windows 模型路由交接](win/docs/model-routing-verification.md)。
- 2026-10-14 全局/项目规则去重：根 AGENTS 改为继承全局通用约束，仅保留平台范围、共享登记位置和 Windows 发布禁区；Windows 保留运行时专属规则。通用技能表集中到全局按需流程，旧技能链接保留转向入口；迁移核对见规则历史索引。
- 2026-10-14 精简根及 Windows AGENTS：只保留当前约束和按需索引，技能/显示契约及完整旧规则快照移至 [规则文档](docs/agent-guidance/history.md)。后续小任务仅读取对应领域；冲突旧规则不再默认加载。本次仅文档调整，未构建或部署。
- 2026-10-13 固化Windows服务器发布流程：新版本使用独立候选目录上传自有服务器，本机保留旧版和运行进程，用户手动点击「更多功能→更新」验收。默认规则已写入根及win/AGENTS.md，具体命令与分阶段验收集中见[服务器发布流程](win/docs/server-release-workflow.md)。引用/契约核对及3个PowerShell示例语法解析通过；本次仅编写文档，未构建、上传或安装新版。
- 2026-10-13 更新发布仓库：按用户要求初始化Aurora_release的发布说明和main/mac分支，main发布Windows、mac发布Mac；发布流程与更新器候选接续事项统一见根RUNBOOK.md「更新发布仓库」。本次未上传更新包，源码origin保持Aurora_agent。
- 工作区已按用户要求分成平级 win/ 与 mac/。原 Windows 项目、脚本、文档、启动入口和生成产物整体移入 win/，历史记录见 win/HANDOFF.md。独立 Mac 开发与验收状态见 mac/HANDOFF.md。

## Next
- Mac真实硬件启动、权限、钥匙串及桌面系统行为验收，条件与步骤见 mac/RUNBOOK.md。

## Other
- 生产 Windows 网关的当前发布见 [多模型部署](win/docs/model-routing-verification.md#生产部署2026-10-14)。来源未确认的原 docs/plans/aurora-desktop-create.md 已原样保留在 win/docs/plans/，不纳入此任务提交。
