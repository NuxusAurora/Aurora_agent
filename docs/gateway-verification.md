# Aurora 网关验证 · 2026-10-12

## 功能结果

服务端和桌面Release构建成功，0警告/0错误；Linux x64自包含服务发布成功。候选桌面基线`bcb48f9`加本任务网关文件/组合入口，包含此前持久聊天和260ms动画；后续进行中的原生重绘任务没有纳入该候选，不以之后的源码变化否定已完成产物验证。

`ClearDesk.GatewayChecks` 42项通过（本机真实HTTP、替代上游）：安全随机令牌/账本不存原文、单实例文件锁、到期/撤销/档位权限、并发预留/额度/每分钟限制、重启未知用量、独立管理鉴权、真实HTTP light/pro模型路由、usage结算、超长输入/额外模型字段拒绝、上游错误不泄密、非法JSON/任意Shell kind/截断/无效usage拒绝、Controller整批预检无部分修改、真实执行上下文、独立实例/重启恢复、取消/超时无迟发计划、取消清理后再请求、缺少供应商密钥不扣额度。

现有Core 88项通过，AgentChecks 12项通过。AgentChecks最初用正斜杠参数触发其路径字符串比较失败，改为项目要求的完整Windows反斜杠路径后全部通过；没有修改CodexPlanner或此回归测试。一次打包命令因外层PowerShell展开变量报错，已核实tar已生成且实际服务器程序集摘要匹配；没有把该命令失败作为发布成功证据。

桌面候选`--variant-smoke`通过：light/pro实际控件、档位保存/忙碌禁用、草稿/聊天保留、取消、72个切换帧、30个pro思考帧、动画和关闭清理、原生桌面容器。实际`pro-chat.png`预览已检查，沿用原系统字体/深色层级/紧凑输入，没有新增界面元素。本轮没有更改视觉布局；该控件测试使用替代规划器，不能作为真实DeepSeek的证明。证据在`artifacts/evidence/gateway/variant/`及`gateway-checks.json`。

## 真实服务器和Windows凭据

- 使用已有known_hosts和`nuxusaurora.pem`认证到`ubuntu@111.229.103.70`。Ubuntu24.04/x64；单独部署`aurora-gateway.service`，`User=aurora-gateway`，状态active/running。
- 网关仅监听服务器127.0.0.1:5284，原有80/443、22及其他监听保持。服务凭据root/0600，账本目录专用服务账户/0700；上传缓存已清理。
- 服务端实际Aurora.Gateway.dll SHA256：`eb91597083aa459a6f9cfd6d6fc64b2f2ab93049e29e20fb3fbd0b0efb2b94be`；协议DLL：`90e89cb864eba0444bc8d55826eb874ec1b71494ec5c8c8b6bf97fda00a705b2`。与本机验证发布一致。
- 本机隐藏SSH隧道连通；签发`aurora-self`，id `09bf12652fba41829eac0c506d7431e3`，90天、100万token、light/pro。原文仅在HTTP签发后内存中处理并DPAPI加密；聊天、日志、Git和服务账本没有原文。
- 在独立测试数据目录通过配置脚本写DPAPI凭据，实际C# GatewaySettings解密并调用部署的`/v1/token`认证成功。随后重启服务器服务，令牌ID及额度仍保持，used=0/reserved=0。
- `health.provider_configured=false`；实际Verify入口请求明确失败并且令牌额度仍0。没有提供或伪造DeepSeek密钥，没有真实DeepSeek请求成功的证据；待用户在本机安全输入密钥后运行Verify完成真实light/pro验收。
- 未写正式ClearDesk/gateway.json，所以现有应用仍使用Codex。独立桌面包已具备完整适配器；当前正式输出有原生重绘任务，后续包必须带协议DLL与更新的deps.json。

## 解耦复查

**通过，范围为App→GatewayPlanner→Protocol→服务端及其Core动作调用链。** 检查了请求时档位快照、IPlanner实际结果反馈、语义上下文写入、配置解密、HttpClient创建/退出、请求取消/超时、账本预留/settle/finally及重启恢复。

服务只引用Protocol/Core，在Linux独立运行，没有WPF/Win32/Codex依赖；协议客户端只引用Core及标准HTTP，依赖通过HttpClient替换。App使用同一个已保存偏好对象注入UI与planner委托；不把偏好读取放进Core，不从UI聊天推导历史。GatewayPlanner使用独立gateway-context目录及既有纯存储适配器，Codex上下文和desktop.json不修改。HTTP结果仍为ActionPlan，Controller/WindowsActions继续完整验证；上游没有执行器、任意Shell入口或组件撤销状态。UI无需认识供应商Key或模型名。

网络实例归App，退出释放；每个请求拥有超时取消源，取消后不返回计划。服务端拥有8个全局并发名额；预留失败不发请求，finally结算并释放；账本持久化失败拒绝继续返回成功，重启保守处理尚未结束的用量。存储单进程锁避免多实例同时覆盖。

保留项：与Core.ActionPlan/PlanSchema及已有PlannerConversation格式的明确依赖属于兼容边界；此次不重构现有Codex提示、Controller或WPF内部协作。JSON账本不支持多实例/商业计费。直接API模式不具有Codex工具或auto_review，用户尚未提供供应商密钥，真实模型质量与完整桌面请求待验证。

操作、路径及密钥输入命令集中见[网关运行手册](gateway-runbook.md)。
