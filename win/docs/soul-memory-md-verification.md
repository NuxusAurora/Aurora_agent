# soul.md 与 memory.md（2026-10-13）

后续[提示词职责整理](prompt-structure-verification.md)已修正整份系统提示里残留的固定问候，并将基础执行规则集中到服务端execution.md；以下文件与存储约定保持。

Windows新增两份独立Markdown。源码和完整客户端/配套网关候选已实现；本任务不替换正在运行的客户端、个人数据或生产网关。

## 文件与操作

正常Windows数据根为`%LOCALAPPDATA%/ClearDesk`；验收使用独立目录。

- `soul.md`：人格设定。首次模型请求创建默认Aurora身份、指挥官称呼及简洁中文表达；可用文本编辑器修改称呼、语言、语气等，下一次请求重新读取。空文件表示不额外设定人格。模型不会写人格。
- `memory.md`：长期指令和稳定喜好；创建Planner时初始化或迁移。仍可在对话里说“记住以后…”、明确更正或遗忘，也可直接编辑文件。新对话归档不清空长期记忆。
- 旧`memory/user-memory.json`及其备份保留。仅在两份Markdown主文件/备份都不存在时首次迁移，保留Id、类型、原话与更新时间。已有`memory.md`不合并旧JSON，避免已遗忘的内容重新出现。旧版客户端仍只读JSON，回退不会自动同步新记忆。
- 对话、显示聊天和任务记录仍由原模块存储，不合并进这两份文件。

memory.md格式示例（手工新增可省略Id/更新时间）：

```markdown
# Aurora 长期记忆

## 指令
以后先回答结果

## 喜好
我喜欢安静的界面
```

自动写入时标题带稳定Id，时间在HTML注释中，原话使用Markdown引用块保存。保持主标题与“指令/喜好”标题；新增条目采用各自标题，编辑原话即可修改，删除整条标题/时间/引用块即可手动遗忘。不要删除自动生成的Id来更正既有条目。普通自由文本不是记忆文件格式；代码和凭据不会作为有效记忆保存。

## 数据与失败契约

文件用严格UTF-8（接受BOM），同目录临时写入、flush、原子替换及一份`.bak`。损坏主文件按内容摘要只保留一份`.unreadable-*`，验证备份并报告；恢复后保存继续保留上一个有效备份。不可恢复/迁移失败明确阻止模型请求，不默默发送空记忆。文件写入失败不发布内存新状态，临时文件尽力清理。

每次请求读取人格和记忆，工具续接使用请求开始时的快照。记忆保存前检查原文件摘要；请求期间有手工修改，保存失败并保留手工内容，重试后重新读取。不引入文件监听或后台任务；摘要检查不提供跨编辑器的完整事务，建议在空闲时编辑。现有取消/超时门禁仍阻止晚响应发布。

人格作为有明确适用范围的系统表达设定传给供应商，原固定问候只保留给没有soul字段的旧客户端。当前用户要求优先。工具目录、审批、账户权限、账本和JSON动作校验仍由原规则拥有，人格不能扩大它们。Protocol新增可省略`soul`字段，Engine不读取本机Markdown；需配套更新完整客户端和网关，旧严格网关不接受新字段。

## 验证与交付

- 本机agent-loop检查：82项（含27项新增Markdown检查），覆盖JSON迁移/不重导、手工修改/稳定Id、逐条遗忘、多行引用、损坏/备份/写失败、请求中修改冲突、人格热读取、实际客户端HTTP快照和付款请求前的损坏拒绝。
- 网关检查：合并前377项，含8项人格专项和真实Kestrel授权传输；旧客户端字段省略、人格/记忆分离、旧问候兼容及原账本/账号/工具回归通过。合并后在main的9a32de3实际提交上重新构建，82本机/404网关项通过（包含已完成的额度提醒与空闲提示），完整客户端/网关候选也由该提交重建。使用替换供应商，没有运行真实模型的人格表达采样。
- Windows桌面Release构建和完整自包含客户端/配套网关发布；交付与证据位于`artifacts/soul-memory-md/`。未修改UI，本轮没有新增视觉或动效验收结论。

从win目录复验（使用新的独立缓存与结果目录）：

```powershell
rtk dotnet build tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj -c Release --artifacts-path <缓存>/loop
rtk proxy dotnet <缓存>/loop/bin/Aurora.AgentLoopChecks/release/Aurora.AgentLoopChecks.dll <缓存>/loop-results
rtk dotnet build tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <缓存>/gateway
rtk proxy dotnet <缓存>/gateway/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <缓存>/gateway-results
rtk dotnet build src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <缓存>/desktop
```

## 解耦复查

通过，范围为SoulStore/MemoryMarkdown/MarkdownFile/UserMemoryStore→GatewayPlanner→Protocol→GatewayEngine/GatewayPrompt。人格、记忆、对话与文件机制各自拥有状态；格式模块不引用UI/HTTP，存储不读工具结果，Protocol只传值，服务端无文件入口。核对实际调用方、取消/失败/清理与diff，迁移、两个数据根隔离、写失败和真实HTTP专项提供证据。Core、工具审批、账户与封存恢复内核没有新增反向依赖。保留既有Planner对数据根/整份记忆快照的依赖；完整发送的人格和记忆仍占模型窗口。
