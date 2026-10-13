# Aurora 浏览器登录 · 2026-10-13

本文件记录注册交付基线。后续已将Aurora「账号」改为先打开个人客户端网页，当前入口、验证和发布状态见[客户端网页入口验证](client-entry-verification.md)。

点击账号自动打开系统浏览器，网页可登录或直接注册并回传结果，随后进入个人账号页。新注册普通账号拥有独立0 Token额度，可登录，由管理员后续调整总上限，原用量与绑定保持。个人页显示用户名、额度/预留/有效期及桌面连接说明。现有账号/管理员角色、DPAPI配置、旧账号HTTP与令牌脚本保持兼容。原生窗口保留服务器地址、重试、取消等待和退出；不再收密码。具体入口、源码和运行命令见[网关手册](gateway-runbook.md#客户端账号登录)。

## 实际验证

- 256项GatewayChecks通过（原186项、33项浏览器授权及37项注册/个人网页检查）：原有回调/Origin/CSRF/S256/单次/有效期/取消/端口/账号失效与真实HTTP回环全部通过；补充注册入口/重复用户名/非法提权或额度字段/零额度登录与拒绝预留/来源限流/落盘失败补偿/重启、独立个人Cookie及管理员隔离/退出CSRF/重置停用到期失效、管理员调整保留绑定/用量/历史/活动预留、桌面注册PKCE回传。模型使用替换供应商，不冒充真实DeepSeek。
- 完整桌面包与Windows x64自包含单文件各22项账号窗口检查通过：自动发起、无本机密码输入、实际账号显示、DPAPI恢复、失败/取消/晚结果/保存失败保持原连接、取消后可退出、旧配置/损坏修复/有效期/忙碌/关闭。closed.json确认窗口释放。
- 单文件27项真实原生工具/独立工作进程/确认UI通过；聊天/输入/开合回归通过，93个可见高度帧原生范围保持，展开/收起各9个不同中间高度。Core、工具实现和聊天源码没有修改。
- 实际浏览器检查了错误密码反馈/清空、成功自动跳转回环完成页，并读回独立客户端browser-result.json中的preview_user与returned=true；390宽度无横向溢出，字段/按钮完整，已恢复正常viewport。Chrome/Edge自动化连接报连接失败，实际像素及操作验证使用Codex应用内浏览器；不能据此声称Chrome已验收。系统字体、Aurora既有SVG、浅色层级、明确标签/焦点/错误/禁用、无新前端依赖；WPF沿用深色样式，增加高度后无不必要滚动。界面审查未发现需保留的通用模板视觉问题；iOS专用API/评分不适用于WPF/网页。
- 补充真实浏览器：独立合成signup_preview从桌面页注册、密码不一致阻止提交、自动回传后进入/client/且0 Token；browser-result.json读回signup_preview/returned=true。网页退出后独立注册standalone_preview也直接进入个人页；连接入口展开步骤，390宽度scrollWidth与clientWidth均375、无横向溢出。管理员测试网站实际把1000000调整为1200000，账号行读回；最终生产注册表单已打开并检查，移除重复提示且标题随切换更新。所有测试账号只存在于独立测试服务，没有代用户注册生产账号。

持久证据在`artifacts/evidence/browser-login/`：gateway-results.json（256）、app/exe各connection.json/closed.json及WPF PNG、native-desktop.json、message-expand.json、网页注册/个人页/390窄屏/管理员调整/生产注册PNG、browser-registration-result.json、desktop-registration-deployment.json、server-registration-deployment.json，不提交生成文件。所有验收密码均为独立合成数据，不使用生产密码。

## 解耦复查

**通过，有保留项；范围为认证/注册/额度调整及直接调用链。** 按[前置约定](plans/aurora-browser-login.md)阅读最终diff与App/MainWindow调用：BrowserLoginStore只持有期限内存事务与账号Id/Revision，AccountStore独立校验密码、协调注册及签发会话；ClientAccess只拥有独立个人网站会话，页面查询经账号身份读取自己的额度，不保存桌面凭据，也不借用AdminAccess Cookie。TokenLedger拥有零额度/总上限调整和失败补偿，计费逻辑不依赖认证或UI；账号不替换绑定，历史/预留不回滚。Protocol只定义有界HTTP/校验；浏览器与监听只归Desktop适配器，HTTP/浏览器/时间有替换入口。MainWindow仍先候选、原子保存、后发布，关闭取消且晚结果不写配置。Core、Engine、工具没有反向认证依赖；没有新增循环依赖或聊天状态共享。重置/取消/双实例/保存失败/注册补偿及会话隔离检查提供行为证据，项目依赖仍为Desktop/Gateway→Protocol→Core。

必要依赖AccountStore→TokenLedger用于真实有效额度校验；用户浏览器仍依赖本机可达网关。已兑换凭据若本机取消/保存失败会尽力撤销，网络中断可能无法确认撤销，此凭据仍受账号重置/退出和最长30天/5份上限控制；不宣称分布式回滚保证。移除可选浏览器入口不影响旧账号HTTP或模型/工具协议。

注册分别原子提交tokens.json与accounts.json，普通账号写失败补偿已验证；进程在两次提交之间崩溃或补偿写入也失败时，可能保留未关联零额度，管理员可撤销。该记录没有账号权限或可用用量，不声称跨文件原子事务。个人网站与桌面退出各只终止自己的会话，这是明确边界。

## 部署与限制

服务器当前`aurora-gateway-upload-registration-20261013-f21a`，active/health ok，只监听127.0.0.1:5284。Gateway/Protocol/Core摘要与Linux候选一致，provider.json与tokens.json摘要在部署前后保持；验收时accounts.json仍未创建。真实SSH隧道start、桌面/独立登录及个人页面200、未知合成账号401、无Origin注册403通过，实际生产注册表单已查看。最初浏览器部署因上传目录0700被cp -a继承而CHDIR失败，install-gateway.sh补发布根755，本次打包上传及远端bash -n/首次安装正常。账号目录/凭据权限未放宽，原80/443入口未改。

正常关闭正式PID24556并更新完整13文件包，启动PID26580；候选摘要逐文件一致。desktop/look/chat/history/variant/context/gateway配置的存在状态及字节摘要保持。旧完整包和旧单文件备份在`artifacts/backups/pre-registration-20261013-f21a/`，最初浏览器前备份仍保留。`artifacts/exe/Aurora.exe`现为165900581字节，SHA256 `ea80a9d516607eed3ea794dec21247190e64d974b2b12efbc9af3b5a50a3cf73`，已含本功能；完整候选在artifacts/browser-login-app，单文件候选在artifacts/browser-login-exe。

验收时没有生产账号/管理员，也没有DeepSeek Key。用户现可自行注册和连接0 Token账号；真实模型调用仍需自行设置管理员、分配可用额度并输入供应商Key。合成完整登录/注册已验证自动回传；系统默认浏览器的具体安装/焦点行为和其他电脑不作为已验证结论。个人页连接说明提示用户回客户端看保存结果，网页不会把认证当成本机保存成功。
