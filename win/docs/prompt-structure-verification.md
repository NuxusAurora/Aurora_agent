# 基础执行规则与提示词组装（2026-10-13）

## 运行时提示精简（2026-10-14）

本次压缩Aurora实际请求中的固定文本：`Prompts/execution.md`、`GatewayPrompt`人格边界说明、`UserMemory.Instructions`及`SoulStore.Default`。保留目标澄清、整桌整理默认流程/实际汇报、授权、诚实验证、人格边界和记忆逐字引用/更正/遗忘/敏感内容排除。工具目录、JSON schema、完整对话与长期记忆快照仍按原契约发送；没有新增按需文档工具，也不把必要约束换成模型无法读取的文档链接。

| 文本 | 修改前字符 | 修改后字符 | 减少 |
| --- | ---: | ---: | ---: |
| execution.md | 1757 | 1177 | 33.0% |
| 默认soul.md正文 | 199 | 120 | 39.7% |
| 记忆提取说明 | 586 | 352 | 39.9% |

以上三段合计减少35.1%；另精简人格包装说明。既有`SoulGatewayChecks`无工具/自定义人格/记忆开启样本捕获的新系统提示为5098字符，把变更段替换回修改前源码重建的基线为5951字符，减少853字符（14.3%）。这不是整次请求或实际Token降幅：schema、工具定义、历史和个人记忆仍占输入，替换供应商的usage为合成数值，未用于节省计算。

Release检查项目构建零警告/零错误；422项网关与84项AgentLoop检查通过，涵盖人格热读取/空值/旧客户端、记忆迁移与冲突、审批失败禁用、真实本机HTTP及账本回归。首次网关全量检查因旧原文断言失败，已恢复清楚的“用户明确提出操作需求时才规划动作或调用工具”约束并重新通过。证据保留在`artifacts/runtime-prompt-trim/`；复验沿用下方命令，网关可用`--prompt <独立结果目录>`执行人格与能力专项。

解耦复查通过：检查四个变更文件及GatewayPlanner→GatewayPrompt→GatewayEngine调用链，仅文本变化；文件/快照归客户端、基础规则归服务端、Schema与校验归原模块，未增加状态、外部依赖或改变取消/失败/清理路径。真实模型语义遵循与Token用量尚未采样。

源码交付时尚未部署；用户随后明确要求部署，服务端执行/记忆提示已按下一节上线。个人`soul.md`/`memory.md`保持，新默认人格只用于后续客户端在尚无人格文件的数据根首次初始化；本次没有发布或安装客户端包。

## 提示精简服务器部署（2026-10-14）

从已验证提交`32b7072212493de1389e526530c93fec1b61a7cd`的干净源码快照发布完整Linux x64自包含网关。相对于生产ca1d247，服务端仅GatewayPrompt、execution.md及UserMemory提示文本变化，复用本节422/84及main上22项检查证据；Linux发布成功，内嵌execution.md与源码逐字匹配。342个清单文件上传后及部署后SHA-256均通过。

在服务器统一`/var/lock/aurora-release.lock`下确认原current、零活动预留、原service相同及1.0.4清单后，使用既有`deploy-release.sh`完成切换：

- 当前运行：`/opt/aurora-gateway/releases/aurora-gateway-upload-prompt-trim-20261014-32b7072`。
- 上一版本：`/opt/aurora-gateway/releases/aurora-gateway-upload-desktop-organize-20261013-6b17-v104`。
- 受保护备份：`/var/backups/aurora-gateway/aurora-gateway-upload-prompt-trim-20261014-32b7072`。自动失败回退沿用原脚本；成功后手动回退须核对最新用量/会话，不能直接覆盖新数据。
- 上传目录同名位于`/home/ubuntu/`，完整候选及证据在`artifacts/gateway-prompt-trim-20261014-32b7072/`。

服务与Nginx均active，运行进程exe指向新release；5284代理/5286业务均仅监听回环，两个health返回ok、provider_configured=true。原账号/账本/provider文件及credentials/service/drop-in/Nginx/更新清单摘要保持。既有隧道的旧协议及soul协议无凭据请求均返回预期401，未出现字段绑定400，未发起收费模型采样；实际Token用量和模型语义遵循仍未测。

本机app/exe两包仍为1.0.2且SHA-256保持，原PID32868及路径保持；服务器客户端更新清单仍1.0.4。新模型请求即使用服务端精简规则，无需更新本机来获得这部分优化。重启会使网站内存会话失效。部署解耦复查通过：只切换完整网关，沿用协议、审批、账本与文件归属，无新增依赖或数据迁移。

以下为2026-10-13职责整理时的记录：完整客户端/配套网关候选在`artifacts/prompt-structure/`，当时未更新现用客户端、个人数据或生产服务；当前部署以上方2026-10-14记录为准。

## 修改与入口

- `src/Aurora.Gateway/Prompts/execution.md`管理确认目标、能力诚实、真实结果、授权范围与输出复查。用户要求已写入：缺少会影响目标/范围/结果的关键信息时，先澄清直到取得必要确认；不能完成、失败或无法验证时如实说明，不虚构能力或完成状态。目标与信息已经明确时不重复询问无关细节。
- 文件作为`Aurora.Gateway.Prompts.execution.md`内嵌进网关程序集，随版本发布，修改后需要重新构建和部署网关；没有运行时文件热加载，也不接受客户端替换基础执行规则。固定资源加载一次，流/reader及时释放，缺失/空资源明确失败。
- `GatewayPrompt.Build(GatewayRequest)`统一返回system/user文本与本轮工具启用状态。Engine只消费组装结果，继续拥有HTTP、供应商/额度/限流、取消与结算；不再散落追加人格、记忆或交互说明。
- 响应Schema继续由程序根据能力生成；NativeToolCatalog拥有工具定义及拆分的浏览器/视觉/任务说明。只按本轮实际启用的能力加入说明，已有失败时说明与上游tools字段同步停用。
- `soul.md`只管理身份与表达，`memory.md`仍管理长期用户原话，两份存储和HTTP字段不变。自定义或空soul的完整系统提示不再残留固定“早上好，指挥官”；没有soul字段的旧客户端只在独立默认人格分支保留原问候。固定问候不出现在execution.md。

说明与工具定义不再把支持像素输入的请求称为“文字模型不能看图”。截图/image_info只证明文件或元数据，只有实际像素上传才可识图；没有view_image入口的视觉能力组合明确说明限制，不宣称可以操作未上传的帧。工具名称、参数、权限校验、图像处理、账户与运行时执行器没有修改。

## 验证

- 先扩大原Soul专项检查为检查整个上游提示词，旧实现稳定失败于`entire composed prompt must not force the default greeting over a custom persona`。原测试只排除`reply只回复…`，漏掉末尾另一种固定要求；红灯输出及原上游提示保存于证据。
- 19项提示词专项通过：自定义/空/旧人格、单一默认问候、基础澄清/诚实规则传递、记忆独立、完整原生/浏览器单独/图像组件单独/缺像素入口/无工具任务/旧共享工具组合、失败后同步停用、非法字符及真实Kestrel授权传输。
- 完整Gateway检查415项与AgentLoop检查82项通过；覆盖原生/旧工具、计划预检、图片/思考续接、取消/超时、账户/网站/账本、完整上下文和记忆迁移等。使用替换供应商，不声称真实模型始终遵守澄清/诚实规则或实际人格表达已采样。
- Release完整网关与Windows x64自包含客户端发布成功；没有修改UI，本轮不增加视觉验收结论。候选、报告及摘要在`artifacts/prompt-structure/`，正常运行仍需配套部署已有soul/memory版本客户端与新网关。

从win目录复验，所有参数使用新的独立输出：

```powershell
rtk dotnet build tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <缓存>/gateway
rtk proxy dotnet <缓存>/gateway/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll --prompt <缓存>/prompt-results
rtk proxy dotnet <缓存>/gateway/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <缓存>/gateway-full
rtk dotnet build tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj -c Release --artifacts-path <缓存>/loop
rtk proxy dotnet <缓存>/loop/bin/Aurora.AgentLoopChecks/release/Aurora.AgentLoopChecks.dll <缓存>/loop-results
rtk dotnet publish src/Aurora.Gateway/Aurora.Gateway.csproj -c Release --self-contained false --artifacts-path <缓存>/server -o <候选>/gateway
```

## 解耦复查

通过，检查范围为内嵌execution.md→GatewayPrompt.Build→GatewayEngine，及Protocol的能力说明/工具元数据和Schema调用链。基本规则属于服务端不可变版本资源，组装器不读用户文件、不持有HTTP/UI/账户状态；Engine使用同一工具启用快照决定工具定义与输入预留。soul/记忆仍为请求值，不能修改原生权限或模型选择。检查实际diff、资源释放、失败/取消/账本路径，以及19项真实HTTP能力组合和415/82回归。保留既有GatewayRequest与工具目录/PlanSchema依赖；不扩大为全仓库重构。模型语义遵循依然需要真实模型采样，提示词不是权限执行器。
