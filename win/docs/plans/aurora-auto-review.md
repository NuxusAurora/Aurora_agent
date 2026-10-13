# Aurora 原生替我批准接入

用户要求 Aurora 具备 Codex「替我批准」的权限。CLI 0.149.0 使用 `exec --approve-for-me -c default_permissions=':workspace'` 明确工作区权限及 on-request + auto_review；不改全局配置，不降级为 never 或 danger-full-access。新版本实际权限以 permission_profile/file_system_sandbox_policy 为准，旧 sandbox_policy 字段可仍显示 read-only，不能仅据旧字段判断。原生预设与 --sandbox 参数互斥。

## 责任与边界

- CodexPlanner 拥有独立持久工作区、每请求临时目录、子进程、工具事件和最终 JSON。通过 CLI 的原生 Shell、文件编辑和网页搜索执行用户明确要求的操作，越界请求由 CLI 原生自动审批处理，不由 Aurora 自动返回批准。
- Core 与 Controller 保留当前组件/模板计划、完整预检和撤销；不添加任意命令/路径动作。系统操作不进入组件撤销栈。模型不得通过 Shell 改 Aurora 配置或替代已有组件动作。
- UI 保持单输入框，成功操作不显示回执；需要澄清、查询答案和失败用现有反馈入口。取消/关闭停止剩余工作并等待进程树退出，已完成系统操作不假定回滚。
- CLI 和超时在实际进程边界可替换，以验证权限参数、最终计划、失败及取消；本机原生 CLI 再验证工具确实可用、自动审批配置实际生效。
- 自动审批需要保留会话供 reviewer 分叉；不使用 --ephemeral。按 Codex 默认将会话记录保存在用户 Codex sessions 目录，仅每请求 schema/最终计划临时目录会清理。
- 不启用自主子代理、全局 hooks 或外部应用发信；权限模式不等同于所有插件已连接。现有配置、组件及底栏动作保持兼容。

## 实施与验收

1. 在 CodexPlanner 使用 --approve-for-me，启用原生 Shell/网页搜索，删除禁止所有系统工具的提示；保留组件 schema，并说明工具操作与组件计划各自执行责任。
2. 更新事件检查，接受已开放工具，识别 failed/error/incomplete turn；不把启动诊断当成功证明。更正超时/取消提示，避免声称系统一定没变。
3. 建立独立进程契约检查：工作区权限、工具事件、失败、无效计划、输出限制和取消清理；运行既有 Core 检查及独立 Release 构建。
4. 用本机真实 CLI 验证配置/工具，并在独立配置下调用同一生产规划器读取实际亮度；如自动审批需本机额外设置，明确报告，不绕过或静默扩大权限。亮度写入验收先记录并在 finally 恢复原值。
5. 检查最终 diff 及 MainWindow 调用链、资源/失败路径，分别记录功能和解耦结论；更新运行/交接信息并仅提交本任务改动。

正式 artifacts/app 目前由其他活动任务使用，先交付独立的 artifacts/auto-review-app；不关闭其正式实例或覆盖其输出。发布切换须检查最新 workbook 资源归属。
