# Pro代码输出失败修复 · 2026-10-15

文本替换未匹配后的自动读回与继续流程见[替换定位恢复](edit-recovery-verification.md)。

## 原因与行为

生产记录显示Pro先成功列目录，随后模型已有可信usage但结果校验失败；登录与模型连接正常。同配置真实SVG请求复现write_file.content为15,258字符，超过原12,000字符约束，返回invalid_response，被客户端显示为“AI网关请求未完成，未返回可执行计划”。上次登录地址兼容修复不覆盖此故障。

新版客户端显式声明large_file_tools_available；原生运行时支持时，网关文件schema、调用参数验证、客户端验证、执行和任务记录使用同一契约：write_file.content及edit_file的两段文本各最多262,144字符，完整JSON参数最多4MiB（包括转义及两段编辑文本）。现有文件执行器仍限制UTF-8文件1MiB并原子写入/读回；路径、外部审批、明确覆盖、唯一替换、取消及未知参数检查保持。Shell及其他工具限制不变。旧请求省略新字段，网关继续给出并执行旧限制，不向旧客户端发送超能力调用。

网关将工具JSON/参数拒绝分类为invalid_tool_arguments，流式客户端显示明确工具参数错误；不将其解释为需要重新登录、不自动重放或额外发起付费修复请求。2.0.3必须先部署配套网关再安装客户端；旧网关严格解析未知字段。

## 验证与运行

```powershell
rtk proxy dotnet run --project win/tests/ClearDesk.GatewayChecks --artifacts-path <任务缓存> -- --large-code <全新证据目录>
# 可加一个去除reasoning和凭据的实际provider响应JSON作为第三参数，只验证参数，不执行模型代码。
rtk proxy dotnet <ClearDesk.GatewayChecks.dll> <全新完整回归目录>
rtk proxy dotnet run --project win/tests/Aurora.ModeChecks --artifacts-path <独立构建缓存> -- <全新证据目录>
```

修复前40,000字符工具调用在ValidateCalls失败；修复后17项专项通过（含实际SVG参数通过/旧能力拒绝、fragmented SSE→HTTP→Planner→文件写读与最终答复、重启保留完整任务、schema协商、文件大小/覆盖/Shell边界）。完整网关464项及模式23项通过；除真实模型复现外，回归使用模拟供应商及隔离数据，不修改用户项目。

## 边界复查

通过，范围为GatewayRequest能力→NativeToolCatalog/LocalTools→GatewayEngine/GatewayClient→GatewayPlanner/NativeToolRuntime→TaskJournal。能力由运行时拥有，Planner只声明；Protocol统一schema与参数边界，不执行文件；执行器继续拥有审批、路径、原子提交/读回与1MiB安全上限；Journal只持久化调用记录。不修改账号/令牌/账本格式、Mac、恢复内核或新增反向依赖。网关仍保留既有计费/预留结算，真实模型复现产生正常供应商用量；不记录推理内容或密钥。

## 交付证据

候选、main复验、生产部署和本机安装回执集中在`artifacts/large-code/`，最终状态见该目录HANDOFF及实际回执。发布使用既有固定网关部署入口、共享发布锁和受保护备份；不发布客户端更新清单。
