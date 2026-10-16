# 主页注册与下载管理

入口为 `https://nuxusaurora.cn/portal/manage.html`。主页使用已有站主账号登录，进入网站后侧栏显示「管理后台」；Aurora 管理页另有「注册与下载」链接。普通成员和游客不能查询管理接口。页面为只读，不提供更改角色、删除用户或修改密码功能。

注册用户表显示昵称、邮箱、提交时间、完成注册时间、待确认/已完成状态、下载请求次数及最近下载时间；支持邮箱/昵称搜索、状态筛选、25条分页。下载记录显示账号、软件/平台、文件及请求时间，可按软件筛选。总览显示已完成注册、待确认、下载人数、下载请求。

## 数据与边界

- 用户数据来自门户既有 users；首次密码与邮箱确认流程、owner配置、Gateway投影、额度和桌面客户端保持。
- 管理接口 `/api/v1/owner/{overview,users,downloads}` 每次通过门户的在线session/verified/owner检查；响应沿用no-store，查询只选择展示字段，不返回密码哈希、会话或邮件token。
- 下载继续由现有 `/downloads/` 登录入口响应，文件存在且当前已验证会话复验成功时，向既有audit_log写入 `download.requested`；记录包含账号、明确文件/版本和时间，不收集IP/浏览器指纹。不存在/匿名/未确认请求不记数。事件写入失败时下载失败，避免静默漏记。
- 统计为开始下载响应的请求，不证明文件传输完成/成功安装；重复请求分别计数。公开 `/updates/` 为已有客户端更新契约，不纳入主页账号下载统计。此前没有账号下载事件，不能补出历史下载者。
- 部署仅增加非个人信息的 `download.tracking_enabled` 审计标记，无表结构迁移，无账号/角色/密码重写；起始时间由该标记显示。
- 解耦复查：portal_admin持有报告查询与事件写入，API组合层注册；aurora_sso只在既有文件响应边界调用记录函数，管理查询不依赖Gateway。静态页面只读分页JSON，不持有凭据、不使用localStorage；请求替换/离页取消，401/403清空并隐藏数据。保留项为门户现有audit_log和会话事务契约。

## 复验与部署

源码在 `win/server/portal-admin/`。`patch_admin.py` 使用唯一锚点接入当前服务器API/SSO/主页，不覆盖无关网站改动，锚点变化直接失败。`portal_admin.py` 是独立可审查的服务模块；manage三文件为页面。后续重新部署原门户/SSO源码时需保留本模块及注册/记录钩子。

服务器候选：`/opt/nuxus-portal/.venv/bin/python <上传目录>/check_candidate.py [SSO测试目录]`，复制当前服务源码至独立TemporaryDirectory，测试显式使用临时SQLite、模拟邮件/网关，不读取生产账号数据。48项门户/邮件/注册/管理测试已通过，包括真实下载路由到临时文件、版本记录、重复计数、缺文件不记、pending/匿名/member拒绝、owner会话撤销、筛选/分页/参数边界与无秘密字段。

浏览器：Node执行 `check_browser.cjs <证据目录> [--live]`；使用现有Edge/Playwright，所有账号API均为fixture。1440px与390px画面已目检，通过分页、搜索转义、软件筛选、故障后清表、普通成员/游客拒绝及无页面异常检查。数据表局部横向滚动，手机页面无整体横向溢出；深色分隔线、系统正文/等宽统计、必要状态文案，无装饰动效。此为Web管理页，不使用iOS原生评分。

部署脚本 `deploy_admin.py` 使用既有 `/var/lock/aurora-release.lock`，唯一备份 `/var/backups/nuxus-homepage/portal-admin-20261015`；先运行隔离测试，再原子写源码并只重启门户API，ready失败恢复原文件。Gateway、Nginx路由、现有文件下载和用户数据库不被替换。当前部署结果另见本文后续交付记录。

## 2026-10-15 交付记录

- 功能源码 `d32b6f2` 已在main实际提交上复验并正常推送；门户/提供者/注册/管理48项，加既有SSO/空间身份11项，共59项通过。部署从该提交导出干净文件，上传逐文件SHA256核对后执行，部署脚本再跑48项通过，返回verified及ready。
- 正式入口 `https://nuxusaurora.cn/portal/manage.html` 已上线；备份及逐文件摘要回执 `/var/backups/nuxus-homepage/portal-admin-20261015/receipt.json`。仅重启门户API，未安装或重启本机Aurora，未调整Gateway或账号。
- 线上实际管理静态资源通过Edge检查（所有账号API为fixture）：表格、搜索转义、分页、筛选、390px布局、故障清表及游客/member拒绝；真实主页资源另验证owner侧栏链接可见、member无入口，且无页面异常。线上三个管理API真实匿名请求均401、no-store。没有用站主真实凭据拉取名单，也没有下载生产安装包来制造统计。
- 浏览器截图、导航验证脚本及服务器回执保存在 `win/artifacts/homepage/portal-admin-20261015/`，截图全部是示例账号数据。用户可用已有站主账号查看真实列表；真实文件传输完成及安装成功不在此统计能力内。直接调用链解耦复查通过，保留门户audit_log与session既有契约。

## Aurora 更新记录（2026-10-15）

管理页增加「Aurora 更新」，显示昵称、邮箱、Windows运行版本、此前最高确认版本、状态及服务端确认时间，可搜索和分页。首次观察显示「首次确认」，高于此前最高版本显示「新版已运行」，新出现的低版本显示「版本已运行」；同一账号同一版本仅记录一次，多个设备不作区分。它证明已认证客户端报告运行该版本，不是安装器成功回执或二进制远程证明；下载请求仍独立统计。旧客户端没有上报能力，历史不可补录。

客户端从2.0.9开始，在启动、凭据原子保存并发布后，以及既有额度检查成功后尝试可选上报。失败不阻断登录/使用，下次检查可重试；退出取消请求，不持久化队列，不上传设备、文件路径、聊天内容。公开更新清单/完整包/差分下载保持无凭据。

跨边界契约：`ClientVersionReporter` POST `/api/v1/aurora/client-version`，只提供自身程序集三段版本；门户固定回环调用Gateway GET `/v1/client-identity`，Gateway从有效桌面session或API key派生唯一空间UUID，旧裸额度令牌不能取得账号身份。门户再次检查已验证账号，在既有audit_log写`aurora.version_confirmed`；按用户行锁/SQLite事务去重，不新增表或改账号/角色/密码。`/api/v1/owner/updates`继续逐次检查owner在线会话，无秘密字段、no-store。版本号属于客户端声明，用户不能指定他人UUID。

验证入口：`ClearDesk.GatewayChecks --version-report`覆盖最小载荷、目标来源、凭据、去重、故障重试和退出取消；`--space <新目录>`覆盖session/API key身份及密码变更撤销。`check_candidate.py`加入`test_portal_versions.py`，在服务器源码独立副本/临时SQLite验证，不操作生产账号。`check_browser.cjs <证据目录> [--live]`加入更新表、首次/升级状态及手机横向滚动，全部账号API为fixture。Windows候选还运行既有原生工具、登录、消息回归，登录探针检查保存失败不触发上报。

部署入口`deploy_versions.py`仅修改API注册、独立版本模块、管理HTML/JS；持有现有发布锁，先跑隔离测试、备份原文件、原子替换、门户ready失败恢复源码，保留用户数据。Gateway需通过既有网关发布入口单独发布，客户端需经候选验证后发布/本机安装；仅上线页面不意味着旧客户端已能记录。

解耦复查：通过；App组合层拥有可选上报生命周期，连接视图只在持久化发布后发出回调，报告失败不进入连接事务；Gateway只返回受认证身份，不持有门户审计；门户独占审计/查询，管理页只读。保留既有账号到额度唯一归属、回环HTTP和audit_log契约，不触及Core、工具、Mac及封存恢复内核。已通过门户53项、Gateway空间身份41项、客户端上报5项及桌面/390px浏览器检查。

### 2026-10-16 最终交付

- 功能提交`09a4896`已在main重新构建，空间身份41项与上报5项通过，正式候选再通过原生工具、登录和消息三组回归后正常推送。登录探针确认仅在保存成功后上报、保存失败不触发。
- 配套网关已部署`/opt/aurora-gateway/releases/aurora-gateway-upload-version-report-20261015-09a4896`，健康及数据摘要保持通过。门户部署再次通过53项隔离测试并返回verified/ready；受保护备份及实际文件摘要回执为`/var/backups/nuxus-homepage/portal-versions-7be90cee56454e2c8dcf701a39d89e1e/receipt.json`。线上实际静态资源通过Edge桌面/390px检查（账号API为fixture），四个管理查询真实匿名请求均401/no-store。
- 2.0.9完整包及差分已发布，完整包SHA256为`71a5ce68853c9d2b83ac06c204170933c3b108b3ad627c1b858f5b08c17491b2`；发布回执保存在`/var/backups/aurora-updates/aurora-client-update-version-report-20261016-09a4896-r1`。第一次上传连接重置后停止；用户明确允许重试，分段上传重组并核摘要后发布成功。分段暂存目录必须在正式预检前移出发布目录，成员清单精确匹配，不绕过预检。
- 同一候选已安装至`%LOCALAPPDATA%/Programs/Aurora/Aurora.exe`，版本`2.0.9+09a4896`；进程响应、可见窗口、程序摘要及启动前数据保持检查通过。完整程序和数据备份受限ACL，保留最近两份完整可恢复备份；本次备份`client-install-3bba4cb3083844178e0851258c974bfc`。原始安装与备份保留回执位于`win/artifacts/update-report-01a14373/evidence/local-install/`。
- 已有真实客户端产生1个账号的2.0.9运行确认事件；只读取了汇总数量/版本，未导出账号名单、令牌或聊天。首次确认按约定显示，不冒充历史升级。候选、交付副本、浏览器fixture截图及脱敏汇总证据保存在`win/artifacts/update-report-01a14373/`。旧客户端仍需更新后才具备上报能力，Mac未修改。
