# Aurora空间统一登录

用户已选择首次验证并绑定原Aurora账号。网站仍拥有邮箱验证、注册密码和会话，Aurora拥有原账号、管理员身份、额度和key；网站owner不授予Aurora管理员。

右侧导航提供“管理你的Aurora”，未登录回本站账号页、未绑定显示一次性原账号验证表单，绑定后通过30秒单次码进入/client/。仅后端确认原Aurora管理员时增加“Aurora后台”。门户每次代理/client和/admin都要求网站已验证有效会话、绑定身份仍有效；管理员还要求Aurora角色仍有效。管理员API继续只接受内部回环请求，浏览器只能经过门户和网关两层会话检查。门户验证真实Origin/CSRF，内部代理按回环契约转换Origin，不公开维护密钥和首次管理员设置接口。

绑定持久化在网关独立0600文件，仅保存网站UUID和Aurora账号ID/认证版本，唯一双向绑定，不存密码；改密码/停用/角色版本变化要求重新验证绑定。请求身份从网站数据库会话推导，不能接受客户端subject/role。内部随机密钥通过独立受保护环境文件共享，缺失默认关闭。SSO码绑定网站用户、网站会话摘要、固定目标及可选桌面request，30秒、单次消费、限量，错误不返回内部细节。

退出网站后门户立即拒绝后续代理；Aurora原Cookie不能脱离网站会话从公网使用。保留桌面凭据/原生API key和额度协议。桌面PKCE开始、兑换继续使用既有网关；网站仅承接浏览器登录及/client的request参数，不能替换回调目标。

验证包括错密钥/公网内部请求/错用户/错会话/重复码/过期码/双向绑定冲突/管理员降权/网站退出、匿名隐藏与直链拒绝、桌面请求完整性；不使用生产账号做破坏性测试。部署备份网关链接、门户源码、配置和Nginx，失败回退；不覆盖数据库及现用客户端。实际部署和浏览器验收结果另记。

## 当前完成与验证（2026-10-15）

- 实现入口：`PortalSso.cs`、AccountStore密码验证适配、AdminAccess角色保留入口；门户与导航集成位于`win/server/portal-sso/`。
- 网关27项专项检查通过，包含真实HTTP内部桥接和SSO后原桌面PKCE确认/兑换；既有网关462项回归通过（模拟模型服务）。
- 门户临时SQLite+模拟私有网关7项检查通过：网站会话/邮箱/CSRF、绑定身份不可注入、实际角色、错误Cookie身份、退出即拒绝、代理Origin及CSP保留。候选与原门户旧测试各有同样两项失败：`test_email_owner_reclaims_squatted_signup_and_revokes_attacker`和`test_inflight_old_password_login_cannot_survive_verification`仍假设验证邮箱会修改密码，与此前简化验证实现不一致；不宣称门户全套测试通过。邮箱抢注验证流程需单独复核，当前任务不更改注册密码语义。
- 浏览器专项通过：Edge headless加载最新站点候选，模拟门户账号API，游客只读/普通账号绑定与SSO/管理员入口/桌面与390px布局/页面无脚本异常；截图已目检，手机入口置于内容上方。未使用生产账号登录或消耗额度。
- 解耦复查通过：门户只从数据库会话推导subject/session摘要，后端每请求比对绑定和Aurora Cookie身份；网关独占角色/额度/绑定，用户输入不能设置身份或跳转地址。导航销毁清理观察器/点击监听，过期异步结果不跳转；减少动态和现有登录收合动画保持。原生API、Mac账本契约、公开客户端更新通道保持。

## 部署与接续

发布从已合并main的干净快照生成Linux网关，不更新Windows客户端。先执行`provision_bridge.py`生成服务器独有密钥和两个systemd drop-in（不输出密钥、不重启）；固定`aurora-deploy-gateway`发布新网关后执行`deploy_portal.py`，后者在发布锁内备份并修改门户/静态站点/Nginx，异常恢复这些文件，不覆盖账号数据库。所有脚本取用部署当时最新站点，断言唯一匹配，保留后续欢迎语/收合/字体改动。

验证命令：`dotnet run --project win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release -- --portal-sso <独立目录>`；门户候选复制生产源和迁移文件到独立目录后`patch_site.py --api portal/api.py`、`python -m unittest test_portal_sso.SsoTests -v`。浏览器`check_navigation.cjs <preview目录>`使用已安装Edge及Playwright，账号接口全部模拟。

部署尚待执行。部署后记录release/备份/匿名拒绝/原生更新仍可用/服务健康，真实首次绑定留给账号所有者操作。
