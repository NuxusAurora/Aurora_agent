# Aurora 工作区规则

## 范围与工作方式
- 默认只处理 Windows（`win/`）；仅用户明确要求时处理 Mac。两目录平级、独立构建/输出/网关数据；Mac 不引用 Windows 源码、运行时、配置或持久数据。
- 主代理执行；只有用户明确要求才使用子代理。保留无关改动，以磁盘现状为准。
- 小修复只查相关代码、做必要验证；不扩大范围，不重复构建或重复检查。先读对应平台 AGENTS，再按任务读取索引中的相关章节，禁止默认通读历史、全部验证文档或技能目录。
- 修改前按 project-workbook 在根 [workbook.md](workbook.md) 登记，结束清理自己的记录/缓存；只在状态、入口、命令或验收信息改变时更新相应交接文档。
- 功能开发/修复/重构先用 decoupling-check 明确边界，结束按实际 diff 与调用链复查；纯文档不触发。
- 完成相关验证后仅提交本任务文件；按 Git 公共目录现有队列串行并入 main，在 main 实际提交上验证后正常推送一次。推送失败立即停止，不自动重试/拉取/变基/强推；无远端不擅自配置。清理已满足条件的任务 worktree，保留主工作区及其他任务资源。

## 产品与发布底线
- 产品 UI 只保留标题、字段、操作和必要短状态/约束/错误，不加介绍、引导、实现或规则解说；用户明确要求说明时例外。
- Windows 版本仅发布到自有服务器 111.229.103.70，复用 SSH 隧道；5284 为回环入口，不改既有网关业务和 80/443。停止 Windows GitHub Release；源码仍推送 Aurora_agent。
- 候选使用独立目录，不覆盖 `win/artifacts/app`、`win/artifacts/exe` 或现用 Aurora.exe；不运行本地 deploy-client.ps1，不替换/重启现用客户端。服务器发布后读回清单/包并确认本机仍为旧版。
- 只由用户点击「更多功能→更新」检查、下载及安装；登录不自动更新，未经另行明确要求不代点安装。发布前必读 [服务器发布流程](win/docs/server-release-workflow.md)。

## 按需入口
| 任务 | 读取 |
| --- | --- |
| Windows 开发 | [win/AGENTS.md](win/AGENTS.md)；其中按领域索引继续定位 |
| Mac 开发（仅明确要求） | [mac/AGENTS.md](mac/AGENTS.md) |
| 启动、构建、发布 | [RUNBOOK.md](RUNBOOK.md) → 对应平台 RUNBOOK 相关章节 |
| 当前状态与接续 | [HANDOFF.md](HANDOFF.md) → 对应平台 HANDOFF 相关章节 |
| 技能触发与路径 | [技能索引](docs/agent-guidance/skills.md)（仅匹配本次任务） |
| 旧决策溯源 | [历史索引](docs/agent-guidance/history.md)（非默认读取） |

规则维护：AGENTS 只留当前有效规则及索引；实现细节/验证证据写主题文档。更新规则时替换旧表述，不继续追加“最新要求优先于下文”的冲突链。
