# Windows 管理员多模型配置 · 2026-10-14

已部署到生产 Windows 网关；部署证据及回退条件见文末。本机现用客户端保持。入口为管理员后台「模型与密钥」；仅支持 OpenAI 兼容 Chat Completions，不新增其他供应商原生协议。

## 使用与契约

1. 「添加模型」填写名称、API 基础地址（包含供应商要求的 /v1/ 等前缀）、密钥和模型 ID。可通过「读取模型」访问该接入的 /models，也可手填模型 ID。每个接入可使用不同地址、密钥、模型。
2. 选择请求格式：OpenAI 兼容发送 max_tokens；OpenAI 推理发送 max_completion_tokens；DeepSeek 思考额外发送 thinking。三者均使用 chat/completions、Bearer 鉴权、JSON 回复和原有工具协议。
3. 填写该模型实际支持的推理等级，逗号分隔；枚举为 default、none、minimal、low、medium、high、xhigh、max。DeepSeek 格式仅接受 default、none、low、high、max。default 不发送 reasoning_effort/thinking；其他值按原文发送。此列表由管理员依据供应商支持情况填写，不表示每个模型支持全部等级。
4. 上下文与最大输出 Token 可同时留空，由 /models 提供；接口未提供规格时，需依据供应商文档同时填写，网关不会猜测规格或发起付费请求。
5. 点「应用」后，分别为 Aurora-light / Aurora-pro 选择接入与推理等级，再点「保存配置」。应用只是当前页面的未保存草稿；刷新页面会丢弃未保存草稿。保存成功后新请求生效，进行中的调用保留开始时快照。

API 地址必须为 HTTPS，回环可用 HTTP；不接受地址中的用户名、查询或片段。最多 32 个接入；配置文件及 provider 管理请求上限 64 KiB，其他管理员/登录请求仍为 4096 字节。密钥留空保留相同接入/地址的原密钥，查询不返回密钥；更换地址必须重新输入或清除密钥，读取未保存接入的模型列表遵循同一约束。清除仅影响该接入。使用中的接入须先切换两个档位再删除。保存使用 revision 防止旧页面覆盖新配置。

选定模型须支持当前请求需要的 JSON、工具及图片能力；供应商拒绝参数或无法完成回复时，仍按原有失败/额度规则处理，不尝试改模型或偷偷降推理等级。普通请求 90 秒，高/xhigh/max 推理请求 300 秒（服务器可配置）；旧工具客户端缺少思考续接能力时，DeepSeek 保留关闭思考的兼容行为。

## 实现与兼容

- ProviderSettings.cs：接入列表、档位、revision 和密钥的单一存储所有者。不可变集合提供请求快照；校验后原子写入 provider.json，失败不发布新配置，Linux 文件保持 0600。
- ProviderModels.cs：共享供应商目录/规格查询服务；缓存身份包含 API 地址与密钥摘要，保留 5 分钟。手工规格只来自显式管理员配置。
- GatewayEngine.cs：按 light/pro 选择快照的地址、密钥、模型、推理等级、请求参数与输出限制；实际模型进入用量记录。工具思考续接绑定账号、请求及供应商/模型/等级/密钥身份，配置改变后的旧续接在付费请求前拒绝，避免跨供应商转发。
- AdminSite/AdminAccess 与 Admin/：既有回环管理员身份、Origin、CSRF、CSP 与无持久浏览器凭据约束保持。新增 POST /admin/provider/models；GET/PUT /admin/provider 返回无密钥配置状态。前端只通过 HTTP 命令读写，不直接访问领域状态；加载晚结果在输入改变、关窗或会话失效后忽略，保存期间禁止覆盖草稿。
- 旧 provider.json 在内存迁移为两个默认 Flash 接入，light=low、pro=max，读取不重写文件；首次保存写入新格式。客户端仍只发送原有 light/pro 字段，无需新客户端。旧单密钥更新 DTO 在默认 legacy 接入配置下兼容；配置自定义接入后须提交完整 connections/light/pro。
- 如将已保存的新格式回退到旧网关，需同时恢复保存前受保护的 provider.json；旧网关无法读取新接入列表。本次受保护备份已保存该文件，手动回退须遵循文末数据条件。

字段约定参考 [OpenAI Chat Completions](https://developers.openai.com/api/reference/resources/chat) 与 [DeepSeek 思考模式](https://api-docs.deepseek.com/guides/thinking_mode/)。

## 验证

Release 构建：6 项目，0 错误、0 警告。ClearDesk.GatewayChecks 完整回归 **451 项通过**，其中新增模型配置/路由检查 **27 项**；全部使用隔离数据、模拟供应商，无真实付费调用。

专项覆盖不同供应商地址/密钥/模型/等级、两种输出限制参数、default 省略参数、元数据缓存隔离、手工规格、旧文件读取不改写、多模型重启恢复、不可变快照、进行中请求不受更新影响、无效路由/等级/重复标识/地址/规格的原子拒绝、密钥跨地址保护、旧 revision 拒绝、模型切换拒绝旧续接、清除密钥不扣额度、实际模型账本记录与预留归零。真实本机 Kestrel 管理接口覆盖管理员鉴权、CSRF、无密钥回显、超过旧 4096 字节的多接入保存及具体表单错误。

实际 Edge 浏览器 **22 项通过**：登录、读取模型、回填规格、添加两个接入、两档不同模型/等级、保存和刷新恢复、密钥不回显、删除使用中接入拒绝、地址变更错误、还原、删除未使用接入、保存禁用状态、密钥清除、无 JS 异常。1280×900 桌面、390×844 窄屏及窄屏编辑对话框截图已视觉核对，表格内部滚动、表单纵向滚动，整页无横向溢出。页面沿用现有灰白色、系统字体、表格和明确字段层级，仅局部添加控件，无全站改版。

在 win/ 或以完整相对路径从仓库根复验（ARTIFACTS 与 DATA 使用新的独立绝对路径，避免复用已有测试数据）：

~~~powershell
rtk dotnet build win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <ARTIFACTS> -v quiet
rtk proxy dotnet <ARTIFACTS>/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <DATA>
rtk proxy dotnet <ARTIFACTS>/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll --model-routing <NEW_DATA>
rtk proxy dotnet <ARTIFACTS>/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll --model-routing-preview <PREVIEW_DATA>
~~~

最后一个命令只运行隔离模拟后台；PREVIEW_DATA/site-url.txt 为预览地址，固定模拟管理员 preview_user / PreviewFixture!234 仅用于此测试入口，不创建生产账号。

## 解耦复查

**通过（本次直接调用链）**：核对最终 diff 及 AdminSite→ProviderSettings/ProviderModels、GatewayEngine→不可变快照/元数据/续接/账本调用链。UI 只提交受保护的命令，存储在成功写入后发布，网络依赖使用注入 HttpClient/Handler，共享缓存不拥有密钥配置。元数据信号量、引擎并发槽与额度预留在 finally 清理；注入的 ProviderModels 由容器释放，直接构造的实例由引擎释放，无重复释放或反向 UI 依赖。快照独立、接口替换、跨地址密钥与续接隔离由专项回归验证。Core/Protocol/桌面工具/恢复内核/Mac 未新增依赖或修改。

保留项：现有 GatewayEngine 继续统一持有提示组装、工具协议与账本结算，这是已有请求边界，本次未扩展为历史架构重构。真实供应商的模型权限、余额、可用等级与功能能力尚未实测；生产部署证据见下一节。

## 生产部署（2026-10-14）

用户明确授权后，从已提交 main b08e284 干净源码快照发布完整 linux-x64 自包含网关；未包含主工作区其他未提交改动。完整 342 文件（另有 package.sha256）经本地摘要、上传摘要及部署后整包读回校验。

- 当前版本：/opt/aurora-gateway/releases/aurora-gateway-upload-model-routing-20261014-b08e284；服务 active，实际 /proc 进程路径已核对，5286 回环业务及既有 5284 SSH 入口 health 均正常。
- 上一版：/opt/aurora-gateway/releases/aurora-gateway-upload-public-https-20261014-0650121。
- 受保护备份：/var/backups/aurora-gateway/aurora-gateway-upload-model-routing-20261014-b08e284，含发布前 provider.json、账号/账本及服务配置；使用固定 /usr/local/sbin/aurora-deploy-gateway，发布锁和备份已执行，成功后的清理仅保留当前/上一版；失败回退沿用已核对脚本，本次未触发回退。
- 发布前活动额度预留为 0。账号/账本/provider 文件、credentials.env、service/drop-in、既有 Nginx 配置及 v1.0.5 客户端更新清单摘要保持；未调整额度、修改模型选择或保存新格式配置，原默认 Flash / low / max 保持。
- 发布源码 451 项隔离回归通过。真实 Linux 候选已在独立临时数据/端口启动，验证新后台控件、默认路由和无密钥回显，未使用生产密钥或付费调用。部署后原 Windows DPAPI 客户端凭据认证通过，真实生产后台与受鉴权 provider 查询已返回新接入列表及两档路由；通过新模型目录接口实际读取供应商 /models 并发现默认模型，未保存配置或发起付费规划。
- 本机 artifacts/app 和 artifacts/exe 仍为 1.0.2；检查时另一个既有运行文件 more-functions/exe 为 1.0.5，其文件、摘要及原 PID 均保持，未安装、替换或重启客户端。
- 持久候选和证据：win/artifacts/gateway-model-routing-20261014-b08e284/，包含完整网关、上传包、源码/构建证明、Linux smoke、回归日志、服务器/本机前后摘要、部署/清理回执与 preservation.json。服务器本次上传副本、压缩包和 smoke/baseline 脚本已在额外读回验证后清理，当前/上一版及受保护备份保留。生成物不纳入 Git。

打开原管理员入口后刷新并重新登录，在「模型与密钥」分别选择 light/pro 的模型和推理等级。重启使原管理网页 Cookie 失效，不更换账号密码。新模型/等级的真实供应商权限和调用尚待使用所选配置验证，部署未进行收费采样。

成功发布后的手动回退须确认未出现新的用量/会话，并且上一版目录仍存在；新格式配置保存后，旧网关回退须同步恢复发布前受保护的 provider.json，不能用旧账本覆盖后续用量。
