# Aurora 自用令牌与 DeepSeek 网关

用户已确认：客户端持有 Aurora 访问令牌，服务端保存 DeepSeek API Key，按 light/pro 路由。先交付本机自用版本，不创建公网服务或购买资源。

## 职责与契约
- `ClearDesk.GatewayProtocol`：有限 HTTP 请求/响应、ActionPlan格式检查、可注入HttpClient；只依赖Core，不拥有桌面执行或UI。
- `Aurora.Gateway`：ASP.NET Core服务，供应商请求、固定服务端模型配置、令牌哈希账本、到期/撤销/权限/额度/并发限制。管理接口只允许本机请求并要求独立管理密钥；上游只用配置地址，拒绝重定向，错误不回传上游正文。
- 桌面 `GatewayPlanner`：请求时快照读取用户已保存档位，拥有独立有界语义上下文；调用协议客户端并返回既有受约束计划。真实执行结果仍经IPlanner反馈，Controller/WindowsActions沿用完整预检，不接受任意Shell。
- `GatewaySettings` 与配置脚本：本机CurrentUser DPAPI存Aurora令牌，独立gateway.json存地址；供应商密钥永不写入客户端。App组合注入，退出释放HttpClient，无配置时保留Codex；配置错误不假定接入成功。
- 保留：现有UI/动画、Codex权限工作流、聊天持久化任务改动。此次直接API模式支持问答与已接入动作，不继承Codex任意Shell/网页工具及auto_review。

## 实施及验收
1. 新建协议/服务，令牌管理脚本提供生成管理密钥、签发、列出、撤销；随机令牌只返回一次，账本不存原文。额度持久化、预留和并发限制原子执行，服务重启回收未完成请求为未知用量，不重放。
2. 接入DeepSeek Chat Completions JSON输出，服务端映射`deepseek-flash`/`deepseek-v4-pro`，限制输入和输出；严格解析计划、usage和finish_reason。上游失败/截断/无效JSON不返回可执行计划，不自动重试有成本请求。
3. 桌面HTTP适配及本机加密配置，light/pro取保存偏好，取消/失败记录真实状态，不影响Codex或共享UI记录；关闭清理网络资源。
4. 用本机替代上游进行真实HTTP回归：鉴权、管理边界、档位权限、配额/并发、撤销/到期/重启、密钥不泄露、非法动作/截断、超时/取消、桌面端上下文和真实Controller预检。构建桌面与服务，回归现有Core和AgentChecks；不把替代上游结果描述为真实DeepSeek接入成功。
5. 发布独立artifacts输出，保存操作文档与验证证据；对照依赖、状态/账本写入、取消/释放路径复查解耦。按项目规则只提交本任务文件，当前分支有远端时正常推送一次。

## 真实接入条件
用户须在本机服务端配置购买的DeepSeek API Key，随后跑真实light/pro请求。密钥不通过聊天发送。本次未授权公网部署；局域网/公网需HTTPS终结并保留管理接口本机限制。单服务实例/本机JSON账本，不作为多实例或商业计费系统。
