# Luna 接入与旧 CLI 清理 · 2026-10-12

用户要求 Aurora 改用“6.0 luna”，随后要求删除旧 CLI。本次将单次调用固定为 `--model gpt-6-luna`，保留 `model_reasoning_effort="low"` 和原生「替我批准」。CLI 查找优先取 PATH 中当前桌面运行时，其次普通 PATH，再兼容旧安装；生产代码不固定缓存版本号，不遍历历史缓存。

旧 `Programs/OpenAI/Codex/bin/codex.exe`（0.149.0）的真实调用返回400，称ChatGPT账号不支持该模型。现有 `OpenAI/Codex/bin/2e5e00daee91c61d/codex.exe`（0.162.0-alpha.17.2）使用同一登录成功，因此问题来自旧CLI兼容性；本次没有购买API额度或改为API密钥。

## 验证

- 12项 AgentChecks 通过，包含新版与旧版同时位于PATH时的优先顺序、参数实际传入进程、工具/本地计划共存、失败/无效/过大输出、取消杀进程树及超时语义。
- 默认生产规划器真实查询亮度返回37%，没有改变亮度；另一次返回 `set_cat_count=1` 计划，验证结构化组件契约，没有执行小猫变更。
- 两次根会话的 `turn_context` 明确记录 `gpt-6-luna` / `low`，CLI为0.162.0-alpha.17.2，权限为 `on-request` + `auto_review` + `:workspace`。详见 `artifacts/evidence/model-luna/actual-sessions.json` 及两个结果JSON。
- 独立Release构建从已提交81e0e1f读取，仅加入本任务CodexPlanner及AgentChecks文件。WPF资源与原正式包摘要一致。Core重建文件因编译路径生成的正则类型名而摘要不同；归一化该类型名前缀后，类型/字段/方法IL/内嵌资源比较一致，部署保留原正式Core文件。此处没有重新声称视觉/动效验收。
- 正式进程16620正常关闭，替换验证后的Aurora.dll，重启19696并找到真实主窗口。DLL SHA256为 `66DE3F098265D8DC065C5B71A5D2E5BCC3B87DC32962A4CAF907F5A1447B173A`；WPF资源SHA256为 `53AF00D5FD68799858DC1B9730B20D2424B53F8999BF296B9A0AD921C7C59FFD`。包比较和运行回执位于同一证据目录。

检查入口为 `tests/ClearDesk.AgentChecks/ClearDesk.AgentChecks.csproj`，传入独立临时目录运行；`--real <目录>` 执行只读亮度查询和组件计划。构建/检查输出应使用 `--artifacts-path <独立构建目录>`，不要覆盖并行任务输出。

## 旧 CLI 清理

已确认旧bin目录只含 `codex.exe` 和 `codex-code-mode-host.exe`，且没有从该目录运行的进程，再按精确绝对路径删除两个文件及空bin目录。User PATH只移除一个精确旧入口，并登记验证通过的新运行时目录；广播环境变更。清理后 `where codex` 只返回新版，`codex --version` 为0.162.0-alpha.17.2。

`%USERPROFILE%/.codex/auth.json` 和 `config.toml` 的前后摘要内部核对一致，没有记录凭据内容，也没有删除会话数据或其他桌面应用文件。回执为 `artifacts/evidence/model-luna/legacy-cli-removal.json`。新版路径由桌面安装器维护；更新后若原目录被清理，需将User PATH调整为新进程使用的有效路径。

## 边界复查与后续

解耦复查通过，范围为 CLI选择→CreateStartInfo→PlanAsync→ActionPlan 的本次差异及直接调用方。模型/CLI选择由现有CodexPlanner拥有，新增内部查找重载仅提供测试输入；没有引入Core/Controller/UI状态或额外管理器。参数不影响请求目录、进程树、超时/取消/失败清理；保留原有输出schema及本地完整预检，不加入模型回退或权限扩大。功能验证与上述边界复查分别成立。

正式包包含长文字展开、底栏悬停及原生审批；聊天记录提交380d39a在本次隔离构建之后完成，尚未包含，后续界面任务可在本任务释放正式目录后接续。并行上下文/图标、light/pro更改未纳入本次产物或模型提交。没有配置Git远端，因此仅创建本地提交。
