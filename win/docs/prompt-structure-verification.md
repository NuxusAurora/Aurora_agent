# 基础执行规则与提示词组装（2026-10-13）

Windows服务端提示词已按职责整理，完整客户端/配套网关候选在`artifacts/prompt-structure/`。本任务不更新现用客户端、个人数据或生产服务。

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
