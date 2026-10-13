# Aurora 替我批准验证 · 2026-10-12

用户授权将应用的权限改为相当于 Codex「替我批准」。本次修改 CodexPlanner 的独立会话及对应验收，不改 Core 组件状态、动作 schema、外观配置或桌面文件。权限提交9917836已由并发底栏任务纳入 artifacts/app 并正常重启；本任务只读核对实际正式程序集，不覆盖其最新底栏或输入条。独立 Release 在 artifacts/auto-review-app。

## 功能结果：通过

- 本机 CLI 0.149.0 实测支持 --approve-for-me。最终调用使用原生预设及 `default_permissions=":workspace"`；实际主会话记录显示 approval_policy=on-request、approvals_reviewer=auto_review、active_permission_profile=:workspace、network=restricted。没有用 never 或完全访问替代。
- 实际 Shell 命令打印验收标记；明确授权的单个临时文件越界写入及读回通过。实际生产规划器调用系统工具查询亮度，返回 37%；另一请求仍生成 set_cat_count=1 的本地组件动作。
- 真实写入通过生产规划器调到38%，独立系统读回38%，finally 恢复37并读回确认；最终系统成功计划 reply为空、actions为空，不重复执行或显示成功回执。原生 reviewer 对能力查询和亮度写入分别给出 low / high authorization / allow，理由为明确授权、目标单一、操作可逆。
- 新增11项独立进程契约检查通过：Shell/文件/搜索事件、失败及未完成 turn 阻止本地计划、原生权限参数不扩大、工具结果与组件计划共存、失败/无效计划/输出超限、取消停止子进程树、请求目录清理、超时不声称系统未变。旧实现先失败4项，修正后通过。
- Core 88项通过；独立 Release publish 成功。发布构建包含当时工作树的界面/底栏修改，本轮未改界面外观，也未把其他任务的视觉验证作为权限功能的证据。
- 正式进程9548启动于实际程序集更新之后，路径为 artifacts/app/Aurora.exe。从该包反射 CodexPlanner.CreateStartInfo，核实 --approve-for-me、default_permissions=":workspace"、启用shell_tool/guardian_approval/code_mode_host，无--ephemeral或冲突--sandbox；DLL SHA256为7EC164D8264FA5A61EB0B379514B0D742A51BF4A83046F103C9BF81195C2204B。该包的mainwindow.baml与权限独立版相同；这是运行产物与配置验证，不作为视觉验收。

## 关键兼容事实

CLI 的 --approve-for-me 与 --sandbox 互斥，不能直接并用。新权限模型的实际策略在 permission_profile / active_permission_profile 中，旧 sandbox_policy 可仍显示 read-only。通过 default_permissions 明确选择 :workspace，不混用旧 sandbox_workspace_write 配置。

--ephemeral 会阻碍 guardian 从保留会话分叉；已去掉。工具调用依赖本机已有 codex-code-mode-host.exe，原来的禁用 code_mode_host 会使 Shell 无法执行；本轮启用它，没有安装额外软件。Codex 会话按默认 sessions 位置保留，工作区文件持久化，每请求临时 schema/plan 在结束时清理。

## 解耦复查：通过（本次调用链）

检查 CodexPlanner → ActionPlan → MainWindow → DesktopController，以及进程、流读取、超时/取消和删除路径。Core 没有新增 WPF/Win32/Codex 依赖，也不接收命令文本；系统工具由 CLI 沙箱与原生 reviewer 所在进程执行，组件动作仍由 Controller 预检及执行。依赖方向没有反向引用或新增共享可变状态。

规划器拥有工作区、单请求目录、子进程和输出；实际 CLI 路径和超时可在跨进程验收边界替换。失败、未完成 turn、未知动作及取消均不返回可分派计划；停止时等待进程树退出再清理。持久工作区与组件撤销不混用。UI调用/关闭契约保留，MainWindow本次只替换旧工具禁用验收断言。

保留项：系统工具执行与稍后组件计划不是全局事务，已执行的亮度或文件操作不进入组件撤销栈；取消无法撤销既有副作用。权限模式不自动接入鼠标、浏览器界面或所有插件。真实调光只在本机一块可调屏幕验证，其他硬件/系统任务逐项核验。

## 复现与证据

命令、源码入口和测试模式集中在 RUNBOOK 的「替我批准与系统操作」。本机输出：

- artifacts/evidence/auto-review/permission-snapshots.json：生产主会话权限摘要（不包含完整会话、指令或凭据）。
- 同目录 brightness-query.json、component-plan.json、brightness-write.json：真实查询、本地动作及读回/恢复记录。
- 同目录 review-decisions.json、runtime-package.jsonl、runtime-observation.json：仅保存实际自动审查结论和正式运行产物核对，不保存内部推理。
- artifacts/auto-review-app/Aurora.exe：独立 Release 输出；缓存和产物不提交 Git。

官方依据：[自动审批](https://learn.chatgpt.com/docs/sandboxing/auto-review)、[权限配置](https://learn.chatgpt.com/docs/config-file/config-reference)、[非交互模式](https://learn.chatgpt.com/docs/non-interactive-mode)。模式含义与可用性以实际会话及本机 CLI 为准。
