# Aurora空间唯一账号政策 · 2026-10-15

## 本地业务会话与异步撤销 · 2026-11-02

本节为当前策略，下文逐请求在线复验及内测清空仅为历史记录，禁止重跑清空脚本。唯一登录权威及账号库已迁至jackysvr1，issuer与UUID保持。官网、作品集、工具介绍和下载继续在原服务器及域名；Profile仅为基本资料和SSO应用导航。Windows网关继续独占业务账号投影、额度与key，Mac仍通过受保护回环HTTP使用共享业务，不共用文件。

`AURORA_LOCAL_SPACE_SESSIONS=true`时，首次授权ticket读取权威身份及安全序号一次，消费ticket、状态刷新和普通业务凭据仅验证本地投影、会话及撤销水位。门户代理只转发实际请求，不额外查询身份/状态。官网本地会话由独立SQLite拥有，普通会话读取/注销不查中央数据库；业务查询仍按原权限访问业务数据。安全事件在账号变更事务内写入outbox，由独立进程按应用密钥签名、独立重试；接收器验证签名后撤销旧序号会话。重复、乱序、晚提交事件和新登录竞态有专项覆盖。通知存在异步传播窗口，登录中心故障不阻断已有业务会话，首次登录和恢复仍需要权威可用。恢复必须在线验证当前密码，Recovery封存内核未改动。

本站owner配置与中央安全序号分离：接收器在启动时以SQLite独立单调版本推送本地owner策略，Gateway持久保存并拒绝旧版本。接收器服务必须`PartOf=nuxus-portal-api.service`，按相同顺序加载门户的三个原环境文件；修改owner配置后重启门户即可同步。禁止把owner写入独立静态副本导致配置过期。

网关兼容发布基线852c0f0，仅叠加AccountStore、SpaceIdentityAuthority、PortalSso、Program四个文件的认证变化。Linux候选完整479项检查及实际旧Ubuntu上的56项统一身份检查通过；Python本地会话等85项回归通过。未修改WPF、客户端包、下载公告或恢复内核，未代验真实账号。运行接线由Sub2API仓库`integrations/aurora-profile/README.md`集中记录。

兼容与回退：默认不开启本地模式，先发布兼容二进制和接收器，签名通知实测通过后才启用。新accounts文档加入撤销与owner版本字段，旧二进制严格解析不兼容；发生故障应保留新二进制、关闭本地模式恢复在线验证，不能用旧账本覆盖新用量，不能直接回退旧二进制。官网旧Cookie需重新SSO一次，中央登录Cookie不清空。

## Aurora后台沿用有效官网会话 · 2026-10-18

用户要求取消进入Aurora后台前必须在15分钟内重新验证密码的限制。`aurora_sso.py`的后台入口现在沿用门户有效会话，同时保留邮箱验证、当前管理员权限、Origin/CSRF、单次授权码及后台代理身份一致性校验；门户原有会话过期、退出撤销和其他管理操作策略保持。

新增回归先在原线上代码复现900秒起拒绝，再在候选上通过56项门户/注册/邮件/SSO/空间身份测试：覆盖899/900/901秒和活跃会话1小时后的管理员进入，以及过期、退出、非管理员和错误CSRF拒绝。测试使用临时SQLite、模拟网关和邮件，未使用真实账号凭据。

定向部署入口为`win/server/portal-sso/deploy_admin_session.py`：使用既有发布锁，核对已部署文件预期SHA256，只替换唯一策略锚点，保留线上下载/统计等额外钩子；以AST核对提交中的identity/status_for/enter策略，运行隔离回归后备份并原子替换单个模块，仅重启门户API，失败恢复原模块。`--check-only`只验证，`--baseline --check-only`验证旧策略。正式执行需传入完整`--commit`和`--expected-sha256`；受限备份及部署回执在`/var/backups/nuxus-homepage/aurora-admin-session-*/`。

直接调用链解耦复查通过：身份/会话仍由门户独占，SSO仅使用现有会话查询结果，Gateway权限及单次码契约保持；没有新增状态、依赖、持久数据或资源生命周期。客户端与Gateway二进制无需更新。

部署完成：源码`b0a989a`已在main验证并推送；生产定向补丁56项隔离回归通过，门户API重启及ready成功，安装模块SHA256为`92f7c2e4419d166b28e10504e5c86c29225451594fe4d0141f3d37ec0d9cd019`。受限备份和verified回执在`/var/backups/nuxus-homepage/aurora-admin-session-1792308251736164438/`；本机证据集中于`win/artifacts/portal-admin-session-20261018-9d1f/`。未代用本人真实浏览器会话进入后台；功能契约由隔离HTTP回归验证，线上模块摘要及服务就绪由部署命令确认。

## 空间返回与管理员指定 · 2026-10-15

已修复显式`aurora_target`入口参数残留：导航初始化即从当前历史条目移除目标/桌面请求参数，保留其他查询和hash，当前页面仍可完成一次授权；浏览器返回或刷新不再重复跳转。门户代理为个人页和管理页现有导航补充固定`/#showcase`的「返回 Aurora 空间」链接。

用户指定的已验证邮箱`nuxusaurora@gmail.com`已通过数据库精确查询映射至owner UUID；仅更新`PORTAL_OWNER_USER_ID`并重启门户，不修改账号、密码、会话或账本。线上内部身份接口实际返回administrator=true。部署脚本`win/server/portal-sso/deploy_navigation_return.py`持有既有发布锁，保留受限备份、失败回滚程序/配置；不要重复运行旧的账号清空脚本。成功回执在服务器`/var/backups/nuxus-homepage/space-return-owner-1792058151935632050/receipt.json`。

验证：11项隔离门户SSO/身份测试通过（含两个页面固定返回入口）；`node --test win/server/portal-sso/test_navigation.cjs`通过返回/重载不重放专项；Edge `check_space_navigation.cjs <独立证据目录> --live`通过桌面/390px导航及实际goBack/reload回归，账号API模拟；`verify_navigation_return.py`线上只读验证管理员权威与公开静态版本通过。未代验本人真实登录会话，新增返回链接的真实账号页面视觉待本人确认。

直接调用链解耦复查通过：门户仍独占身份与owner配置，导航仅清理自己的交接参数，代理仅追加固定同源返回链接；无新增网关反向依赖、共享状态或会话写入。

最新客户端状态：1.0.10界面修复与自包含验收通过并已发布，包含空间8–128位恢复密码协议；以下“客户端暂缓”段落为当时记录，当前发布回执见[客户端界面修复与发布](client-ui-release-20261015.md)。实际安装仍由用户手动更新。

用户要求取消独立Aurora账号，并确认当前没有正式用户、允许清空内测数据；不执行账号绑定或额度迁移。本文替代旧[空间SSO绑定方案](plans/aurora-space-sso.md)的身份政策。

## 实现与边界

空间门户唯一拥有邮箱、密码、邮箱验证、用户会话与owner身份。已验证空间账号直接进入Aurora；删除旧绑定表单，游客权限不变。Gateway的accounts.json仅保存空间UUID对应的额度/桌面会话投影，不允许这些投影使用本地密码登录。旧登录、注册、创建独立账号和管理员初始化HTTP入口在`AURORA_UNIFIED_SPACE=true`时返回410；空间密码和管理员角色不得由网关修改。

网关通过受保护回环`/api/v1/internal/aurora/identity`查询真实空间身份、昵称、密码/角色不透明版本；门户从数据库读取，浏览器不能提交角色或身份版本。公网Nginx阻断internal路由；请求仍必须有桥接密钥及真实回环来源。投影初次创建独立零额度，重复进入不重复分配。管理员仅来自配置指定的已验证空间owner UUID，不将首位注册者自动提升。

桌面会话、API key、网页会话使用不可变账号ID；允许昵称重复，不以昵称比对权限。每次使用凭据在线复验空间版本，密码重置、账号删除/未验证和管理员降权立即拒绝旧身份；服务不可用时拒绝访问。状态刷新会更新投影版本并撤销旧桌面会话。SSO仍使用30秒单次码、门户会话摘要与固定目标；桌面继续原S256/PKCE兑换和原子保存。

恢复密码仍经过既有安全适配器和网关AccountStore在线复验，转交空间密码校验；不复制空间密码或哈希、不使用随机投影密码验证恢复、不修改封存恢复内核。客户端协议接受空间账号8–128位密码；旧1.0.9客户端本地恢复校验仍要求10位，新客户端候选1.0.10修正此限制。

## 清理与部署

部署先发布兼容Linux网关，再在现有发布锁内执行`win/server/portal-sso/deploy_unified_space.py`。部署脚本停止门户/邮件/网关写入，事务内清空门户users、sessions、email_tokens、applications、invitations、outbox、rate_limits、audit_log；移出网关accounts.json、tokens.json、api-keys.json、portal-bindings.json，保留provider.json、模型配置和无关服务。内测旧凭据、额度、历史用量全部失效。

清理前保留root0600受保护快照到`/var/backups/nuxus-homepage/unified-space-20261015`；不自动用旧数据恢复已提交的清理。脚本失败保存failure.json，人工检查服务与事务状态后接续，不能重复执行或覆盖备份。既有受保护历史备份按原规则保留。

清空后owner配置置空。需本人重新注册并验证空间账号，再由服务器维护者将该已验证账号UUID写入`PORTAL_OWNER_USER_ID`并重启门户；不创建默认管理员/默认密码。此后空间角色即为Aurora管理员身份来源。Mac源码未修改；Windows仍独占账本，共享身份契约继续由Windows网关提供。

## 验证与当前状态

- 36项统一身份检查通过，含真实Gateway HTTP、空间直入、不可变ID、PKCE兑换、8位恢复密码及密码重置撤销旧凭据；身份服务使用可替换模拟响应。
- 原网关464项检查通过，供应商为模拟服务；旧SSO27项兼容检查通过。
- 服务器独立源码副本上门户/SSO/身份权威/清理/提供者共46项通过，使用临时SQLite和模拟邮件/网关，不写生产账号。
- 浏览器Edge实际加载线上站点静态资源并替换候选导航模块，账号API模拟；游客限制、无绑定直入、管理员入口、桌面及390px展开侧栏通过，截图已目检。
- 源码9e312d4已在main并正常推送origin/main；该提交干净快照上的36项统一身份专项通过。Linux网关及门户已部署，线上15项检查通过，内测身份/账本已清空。
- 1.0.10客户端独立候选构建成功，46项连接检查、25项恢复检查通过且恢复窗口已目检；更新发布暂缓：既有MoreFunctionsProbe仍期待已移除菜单项，局部校正后又发现360宽模式选择文字裁切（截图中Aurora-light被截断）。该显示问题与本次身份功能无关，未扩大修改或发布未通过验收的客户端；临时测试修订已撤回。
- 实际邮件送达和本人新账号登录未代验；空间owner配置已清空，需本人注册验证后明确指定UUID。

验证入口：`dotnet <GatewayChecks.dll> --space <独立目录>`；门户`python -m unittest test_portal_sso.SsoTests test_space_identity.SpaceTests test_reset_accounts.ResetTests tests.test_portal.PortalTests tests.test_providers.ProviderTests -q`；浏览器`check_space_navigation.cjs <证据目录> --live`账号API均模拟。

解耦复查通过（限本次直接调用链）：检查空间权威→网关投影→SSO/桌面/额度/恢复的状态归属、持久化、取消及失败路径；空间不依赖桌面或工具，Core与恢复内核没有反向身份依赖。SpaceIdentityAuthority的HTTP边界可替换并由DI释放，SSO单次码和PKCE生命周期保持；账号落盘失败补偿零额度。保留必要的网关到空间回环同步查询，5秒超时且失败关闭；不将此描述为可离线登录。36项专项提供身份版本变更、故障和单次码证据，既有回归验证协议兼容。

## 线上回执

Gateway当前`/opt/aurora-gateway/releases/aurora-gateway-upload-unified-space-20261015-9e312d4`，固定发布入口成功，health/provider_configured正常，发布阶段数据摘要保持；随后用户授权重置事务成功。门户清空3个users、44个sessions、3个email_tokens、3个outbox、3个audit_log及52个rate_limits，其余授权表原为空；所有表余数0。网关移出accounts.json、tokens.json、api-keys.json，portal-bindings.json原不存在；provider.json摘要保持。

受保护快照、portal-reset.json、receipt.json及15项verification.json在`/var/backups/nuxus-homepage/unified-space-20261015`；网关发布回退和cleanup.json在`/var/backups/aurora-gateway/aurora-gateway-upload-unified-space-20261015-9e312d4`。旧内测凭据仅留在受保护历史/回退快照，不再参与在线鉴权，不自动恢复。门户/API/邮件/网关服务ready，公网内部身份接口404，旧独立登录410，匿名管理/客户端/下载401，旧1.0.9更新入口仍200。

1.0.10候选及持久证据位于`win/artifacts/client-updates/1.0.10-unified-space/`。未上传该客户端、不更新latest.json、不替换或重启本机现用程序；当前公开客户端仍1.0.9，8–9位空间密码的恢复功能需后续通过客户端验收并发布1.0.10后可用，正常空间浏览器登录由服务器统一。
