# API key与双登录入口验证

2026-10-13，Windows范围。完成源码、独立候选与验证；没有替换运行中的桌面包，没有部署生产网关。

## 当前行为

Aurora右上角与标志右键入口改为「登录」。点击先选择「登录账号」或「使用 API key」；选择账号后打开既有浏览器单次授权流程，直接使用关联额度。选择key显示服务器地址与掩码输入，按钮为「登录使用」，仅调用`GET /v1/token`验证后保存连接，无需浏览器账号Cookie、用户名或密码。

个人网页`/client/#keys`可按名称创建、复制、撤销自己的key。完整key仅创建响应与未关闭的结果中显示一次，查询只有掩码；关闭、离页与退出清空结果。每账号至多20个有效key，新建时回收自己的已失效key元数据，独立结算历史保留。Key沿用所属账号的真实额度/档位，创建不增加额度、不重置用量；可创建零额度key，付费请求仍被拒绝。有效期最多365天且不超过额度；密码重置、停用、角色变更、额度到期/撤销使旧key失效。普通网页退出或桌面账号退出不会撤销独立key，桌面key模式「断开连接」只删除本机配置。

消费额度切到API Key时，账号请求显示「登录使用」，key请求显示名称和短Tracking ID；旧记录显示「未确认来源」，旧独立令牌显示「旧令牌」。来源由真实认证→预留→结算写入，不按模型/档位猜测。CSV包含使用方式并防止名称触发电子表格公式。最新使用日期只取当前保留的500条结算记录，无记录显示`—`，不声称无限历史。

## 源码与契约

- `src/Aurora.Gateway/ApiKeyStore.cs`：独立version1 `api-keys.json`，仅持久化SHA256哈希/掩码后缀/账号Id和Revision/期限/撤销；同目录临时文件flush、原子替换后发布内存，Unix文件0600，坏文件启动拒绝重置。`GatewayCredentials`单向组合key与原账号/旧令牌认证。
- `TokenLedger.cs`：仍唯一拥有额度、并发预留和结算；可信`LedgerAccess`携带认证来源，`Reservation`把来源交结算。新增可选历史字段兼容旧账本；进程崩溃时原账本预留恢复保持保守扣额，无法确认的来源不伪装成登录。
- `ClientAccess.cs`、`BrowserLoginSite.cs`：key查询和命令身份来自复验个人Cookie，创建/撤销要求Origin与CSRF；请求只能提供名称或自己的key ID，不接受账号、额度、角色选择。
- `Auth/client.html/css/js`与`usage-source.mjs`：表单、结果、撤销确认和请求生命周期；复用既有纯图表模块。文本使用textContent，key不进入URL或浏览器持久存储。
- `ClearDesk.GatewayProtocol/ApiKeyProtocol.cs`：有界key格式和HTTP DTO；`GatewaySettings.cs`兼容原账号/旧令牌并支持key DPAPI原子保存。`GatewayConnectionWindow`拥有方式选择/瞬时输入/HTTP取消，`MainWindow.GatewayConnection`保持候选→保存→发布。关闭/取消/保存失败不发布晚结果，也不自动撤销用户key。`App.xaml.cs`只调整未连接入口提示。

## 验证结果

证据与完整候选保存在`artifacts/api-key-login/`，源码摘要见`source-manifest.json`，包摘要见`delivery-manifest.json`。独立源码基于`548f6b1`加本任务变更；并发任务栏/标志动画后续改动未混入此候选，当前工作区的其他任务改动已保留。

- 网关354项通过，其中38项key专项：无Cookie直接真实HTTP token/plan，账号与key同一额度扣额/来源，哈希持久恢复与Windows DPAPI，个人Cookie/Origin/CSRF与字段注入，跨账号查询/撤销，密码/角色/停用/期限/额度撤销，零额度、上限、替换失效key、原子写失败清理和坏文件保留。
- WPF33项通过：入口选择不自动开浏览器、账号回传、key掩码输入/默认动作、保存恢复、HTTP失败/取消/关闭晚结果、保存失败保持旧配置且不撤销key、断开、忙时禁用、关闭清理。`evidence/connection.json`与`closed.json`，实际窗口PNG已检查；无真实账号密码或模型费用。
- 客户端36项检查通过；图表8项、用量来源/同名key分离/CSV11项断言通过。客户端实际浏览器1280与320宽度通过创建/复制/关闭清空/具名撤销；名称中的尖括号按文本显示。宽屏表格、窄屏表单与撤销状态、登录使用图表截图在`evidence/`。
- Desktop/Gateway独立Release发布通过；最终diff与代码审查无未解决的本次缺陷。沿用系统字体、克制深灰色、明确焦点/禁用/错误状态、必要标签与操作，无新增介绍或实现说明。

复验命令从`win/`执行，输出使用新的独立目录（测试不会自动清空旧数据）：

```powershell
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj --artifacts-path <build> -c Release -- --api-key <checks>
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj --artifacts-path <build> -c Release -- <full-checks>
rtk proxy dotnet run --project tests/Aurora.ClientConsoleChecks/Aurora.ClientConsoleChecks.csproj --artifacts-path <build> -c Release -- --checks <console-checks>
rtk proxy node --test tests/Aurora.ClientConsoleChecks/charts.test.mjs tests/Aurora.ClientConsoleChecks/usage-source.test.mjs
rtk proxy artifacts/api-key-login/app/Aurora.exe --connection-smoke <wpf-checks>
```

## 解耦复查与限制

### 置顶登录窗口与连接提示（2026-10-15）

MainWindow.GatewayConnection创建登录窗口时设置Owner为当前主窗口，使用Windows所属窗口层级保持在置顶主窗口上方；不改变用户置顶偏好，不增加全局置顶窗口或订阅。关闭仍沿原生命周期取消登录并清除凭据输入。

GatewayPlanner仅在调用网关PlanAsync的边界识别异常链中的SocketError.ConnectionRefused，向Light和Pro显示用户指定的「请先登陆」；未配置连接也显示同文案。文案不代表鉴权结果，不清除旧凭据、不自动打开登录；DNS等其他错误分类保留。工具执行错误不进入这一转换。

修复前真实WPF探针因Owner缺失失败，模式回归因拒绝连接文案失败；修复后开发构建零警告/零错误，23项模式检查通过。窗口探针覆盖置顶/取消置顶和主窗口激活后的原生Z序、重复打开与已置顶时新开登录。最终候选与安装证据在`artifacts/login-layer-20261015/`。

解耦复查通过：限UI所属窗口关系和Planner网关错误边界，无新领域状态、反向依赖、计时器或生命周期订阅；账号保存、网络认证、工具执行和恢复内核契约保持。

**通过（本次调用链）**：AccountStore与ApiKeyStore没有循环引用；Engine只接可信额度身份，无账号/key文件或网站会话依赖。Core、Aurora.Tools、恢复内核没有本次改动。key状态/账本/网页Cookie/桌面保存各有单一归属；跨边界只传明确DTO和只读结果。实际检查了Program→凭据组合→LedgerAccess→Engine/Reserve/Settle、ClientAccess→key命令以及窗口→HTTP→候选/保存/发布；锁顺序无反向调用，异常/取消/关闭路径与失败发布通过专项证据验证。必要保留依赖是AccountStore.Profile对额度有效性复验，以及key对所属账号认证版本的绑定。

**待生产接入**：要在当前实际Aurora上使用，需后续更新客户端与匹配网关完整包（包含Protocol/Core/deps），保留accounts/tokens/provider数据并由服务账户创建api-keys.json。当前生产服务器仍无本次key端点，真实供应商付费key链路未验；本次HTTP使用模拟供应商。恢复功能仍要求客户端账号密码，key不能绕过封存的密码验证，恢复操作需切回账号登录。

更新后无需因旧官方地址重新登录：兼容规则、凭据保留与验证入口见[登录保留验证](login-retention-verification.md)。

Pro在模型返回较长代码后提示网关未完成，与登录无关；原因、能力兼容及验证见[代码输出失败修复](large-code-verification.md)。

### 中文空间昵称登录（2026-10-16）
桌面端曾将空间昵称当作旧英文账号标识：BrowserLoginProtocol.ExchangeAsync经AccountProtocol.ValidateReply拒绝中文；GatewaySettings保存/恢复以及PersonalizationPreferences读取也沿用同一英文限制。现在回复及本机保存统一采用DisplayName契约（1至40字符、禁止控制字符、保留文字及大小写），个性化键继续小写以兼容已有英文设置。旧独立账号标识、身份UUID、令牌、权限、额度与恢复内核不改。

修复前中文回复校验稳定失败；修复后38项登录保存/恢复检查、41项统一身份检查通过。完整单文件候选通过native-tools、connection、message检查；connection共54项，使用“小白 Aurora”验证成功登录、DPAPI保存、个性化应用、取消/失败保留和退出清理，saved.png已目检。证据位于artifacts/chinese-login-20261016/。复验使用GatewayChecks的--login-retention及--space，完整候选按scripts/deliver-candidate.ps1验证，再通过scripts/install-client-candidate.ps1交付；安装回执与真实版本以该目录的install-evidence为准。真实生产账号授权仍由用户操作。

解耦复查通过：仅Protocol拥有昵称输入契约，Desktop保存和偏好消费；没有新增领域状态、订阅或反向依赖。个性化仍沿用公开昵称索引，昵称变化后的偏好迁移属于既有架构限制，不作身份凭据使用。
