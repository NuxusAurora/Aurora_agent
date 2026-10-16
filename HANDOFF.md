# Handoff

## D盘迁移交接（2026-10-16）

- 下次在 Codex 打开 D:/Code/codex/codex-work/New project 14，以 D 盘副本继续工作，避免两边同时修改。
- 全量复制 34,371 个文件、20,736,041,138 字节，逐文件 SHA-256 比对全部一致；包括 Git、忽略产物及其他任务未提交内容。校验回执在 D 盘 rtifacts/workspace-migration-20261016.json；此后仅补充本次交接文档和提交元数据。
- 网站历史脚本及文档已提交并推送 0de692；26 个 Python 脚本语法检查通过；旧邮箱验证补丁已注明被当前注册流程替代。未运行服务器部署或本机客户端安装。
- 保留其他任务未提交文件：workbook.md、win/docs/gateway-runbook.md。不要自动提交、覆盖或清理其活动记录。
- 迁移收尾已完成：按用户授权删除 C:/Users/jacky/Documents/ChatGPT/New project 14 旧实目录，共34,381个文件、20,736,073,424字节；未建立junction。删除前完整SHA-256核对，11份差异原件及一条新增旧检查点已保留到D盘。
- C盘可用空间从38,757,564,416增至59,561,979,904字节（净增约19.38GiB，含并发系统变动）；D盘项目、原有未提交内容及LinkOS运行任务保留。旧聊天由用户自行删除。证据与历史记录见[迁移说明](win/docs/workspace-migration.md#old-copy-removal-completed-2026-10-16)。

## Completed
- 2026-10-16 最新源码711e860已封装标准Windows安装包2.0.9：安装/升级/重装/卸载及模拟数据保留40项、安装后菜单/更新语义36项通过；真实鼠标旧探针失败单独保留，不计通过。正式客户端未替换，网页仍为单文件下载。安装包路径、摘要及验收边界见[最新安装包](win/docs/installer-verification.md#最新本地交付2092026-10-16)。
- 2026-10-16 仅修订旧StartupMotionProbe以适配独立顶层窗口及当前紧凑高度；生产客户端功能未改。窗口/裁剪/清理及启动相关回归、证据与解耦结论见[启动探针修订](win/docs/startup-motion-verification.md#2026-10-16启动探针对齐当前窗口结构)。
- 2026-10-16 D盘迁移后Git、Windows全新独立发布及运行验收完成：7项目从D盘还原，原生工具29/连接54/首次打开12/项目窗口61项及消息探针通过，新产物未发现旧C盘根依赖。旧startup动画探针已知空值失败保留记录，以现用首次打开探针补验；未修改源码或安装/部署。候选、截图、路径核对及限制见[迁移验收](win/docs/workspace-migration.md#d-drive-build-and-runtime-verification-2026-10-16)。
- 2026-10-16 后续已归档旧迁移空闲聊天并结束42个旧根专属工具进程，可读取进程复查未见旧根工作目录，LinkOS任务仍运行。用户随后要求彻底删除旧聊天，现有工具仅支持归档，未执行永久删除；取消junction方案，旧C盘副本仍保留。详见迁移说明的后续记录。
- 2026-10-16 D盘迁移依赖核对完成：受跟踪脚本未发现旧根硬编码；旧路径主要在obj与历史证据。确认51个后台工具进程仍以C盘旧目录为工作目录，27个最近聊天仍绑定旧根；保留旧副本，尚未释放C盘空间。范围、证据与释放条件见[迁移说明](win/docs/workspace-migration.md#dependency-audit-2026-10-16-americalos_angeles)。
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
