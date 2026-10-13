# 管理网站验证

2026-10-12完成管理员网站，部署目标为原有`ubuntu@111.229.103.70`网关。来源与操作见[运行手册](gateway-runbook.md)，前置契约见[计划](plans/aurora-admin-web.md)。

## 功能证据

- Release构建0警告/0错误；JavaScript `node --check`及Windows PowerShell解析通过。
- GatewayChecks共68项通过（原42项与新增26项），只使用模拟供应商。新增覆盖管理员鉴权、真实TCP来源与Host、CSP、跨站登录、票据一次性/30秒过期、HttpOnly/SameSite Cookie、Origin+CSRF、8小时过期与退出、密钥不读回、原子持久化/无效写入保留原值、旧环境密钥不复活、进行中请求旧快照/新请求热更新、输入输出用量、旧账本兼容、500条上限保留累计扣额、保守结算及重启恢复。
- 实际服务器使用自包含Linux x64发布，服务独立账户仍为`aurora-gateway`，健康状态ok且`provider_configured=false`。首次网站发布为`/opt/aurora-gateway/releases/aurora-gateway-upload-admin-20261012-final-b419`，Gateway DLL SHA256为`f09203fb3cd73df85b10f1ad86e023acaa50ad483d869f139f9bdc8a8ef36b59`，与本机构建一致。网页配置文件`provider.json`为`600:aurora-gateway`。
- Chrome通过真实SSH隧道自动登录，URL片段立即清除。保存原有模型且密钥留空后显示成功，服务更新/重启后配置文件保留；现有自用令牌仍为有效、100万额度、已用0、预留0。检查了令牌表、无档位时阻止创建、撤销确认并取消、请求记录空状态、退出后的登录页；未撤销自用令牌或签发测试令牌。
- 实际宽屏及390×844窄屏预览已查看。系统字体、灰白层级、左侧/横向导航、表单分区和紧凑表格；窄屏退出入口补齐，表单纵向滚动。无外部字体、图标包、渐变装饰或前端框架。最终控制台无error/warn。宽屏截图保存在`artifacts/evidence/gateway-admin/provider.png`，检查JSON在同目录`checks.json`。窄屏画面已实际查看，完整页面截图接口超时，未声称已保存最终窄屏截图。

## 解耦复查

通过，仅覆盖本次网站、配置和用量的直接调用链。逐项检查Program/AdminSite→AdminAccess/ProviderSettings/TokenLedger及Engine→ProviderSettings.Snapshot/TokenLedger.Reserve/Settle：浏览器只调用明确HTTP命令/只读查询，不能访问配置原文或可变账本；Engine不依赖页面或管理员会话。配置写成功后才发布快照；账本额度与历史共用原子提交，取消和未知账单显式保守结算；会话只在内存，过期/退出/重启清理。HTTP处理器/时钟/数据目录可替换，验证已覆盖替换与生命周期。桌面协议、Core、Controller和现有Codex流程没有修改。

保留必要单实例文件账本及组合层依赖，不新增数据库/事件总线。近期图表仅代表保留的最近500条记录，累计扣额从全部令牌账本读取，不作人民币账单或供应商余额。服务端仍仅监听回环并通过SSH访问，不改变既有80/443服务。

## 尚待用户输入

尚无真实DeepSeek Key，实际供应商调用/余额未验证；保存密钥成功不等于供应商连接成功。用户可在网站输入Key后按运行手册执行light/pro纯问答验证，再启用桌面网关。网页签发的访问令牌原文仅显示一次，用户自行复制保存；供应商Key不会显示或保存到客户端。

## 正六边形与三个小三角（2026-10-12）

- `Admin/logo.svg`只读复用桌面Aurora-light几何坐标：中心正六边形，三个等边小三角相隔120°，移除字母A。登录、导航及HTML标签图标声明共用该内嵌资源；36×36 CSS尺寸及`object-fit:contain`保持比例。继续沿用系统字体、灰白层级和克制的单色图标。
- 独立Linux x64自包含发布及检查构建成功；68项现有GatewayChecks全部通过，仅调用模拟供应商。当前服务器发布为`/opt/aurora-gateway/releases/aurora-gateway-upload-mark-20261012-d521`，Gateway DLL SHA256为`f348632648b909ad93efda3356b2e2a95b7ec0a3696921c2f2aa225e409aedf0`，与发布候选一致。更新前预留额度为0；更新后健康ok、配置状态仍为false。
- 实际HTTP：`GET /admin/logo.svg`返回200和`image/svg+xml`；没有会话的`/admin/overview`仍返回401。真实Chrome宽屏查看了导航及退出后的登录页，资源成功加载、约36×36、图形未拉伸、三个三角及中心间隙清晰，恢复登录并保留配置页；控制台无error/warn。截图为`artifacts/evidence/gateway-admin/logo.png`及`logo-login.png`。标签资源声明已检查；自动化扩展会叠加自己的标签徽标，未把该徽标当作原生favicon像素验收。本次没有新增动效或重新验收窄屏。
- 解耦复查通过，范围仅为HTML/CSS/SVG→AdminSite静态资源→AdminAccess精确GET白名单。SVG无脚本或外部引用；仍先验证真实回环来源与Host，再允许静态资源，CSP继续限制同源图片，管理员API会话规则不变。无新状态、定时器或资源生命周期；未引入页面到Engine/账本的依赖。
- 构建验证后出现另一任务的桌面/网关/Protocol工具开发改动，保留且未重建或纳入本次发布。服务器及`artifacts/gateway/`使用已验证的完整候选，基线为管理员网站提交`ac98f14`加本次图标变更。
