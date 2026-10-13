# Aurora 客户端网页入口 · 2026-10-13

点击Aurora「账号」先打开个人客户端网页。网页已有登录状态时显示账号/真实额度及「使用此账号连接 Aurora」；未登录时保留此次桌面请求进入登录/注册，成功自动回传并返回个人页。原生窗口保留地址、重试、取消、退出及保存结果。具体入口、源文件、期限和复现命令集中见[网关手册](gateway-runbook.md#客户端账号登录)，原注册/0 Token行为沿用[注册基线](browser-login-verification.md)。

## 实际验证

- 最终GatewayChecks在新的独立目录270项通过，含新增14项：真实桌面入口URI、非法request、个人会话/Origin/CSRF、身份字段注入、单次授权码/PKCE、绑定额度与用量、请求到期和密码版本撤销。原账号/注册/管理员/模型协议检查继续通过，供应商为替换实现。中间复用已完成的目录时，原生工具fixture的overwrite=false因文件已存在导致失败；确认来源后使用全新目录，未更改产品行为以绕过失败。
- 完整桌面包及Windows x64自包含单文件各22项账号窗口检查通过，closed.json确认释放。覆盖实际账号显示、DPAPI、自动打开、错误/取消/晚结果/保存失败保持旧配置、退出/修复/忙碌；本次只改入口URI、账号提示与工具提示，没有改Core、工具、聊天或原生布局源码，不重复宣称历史27项真实工具/93帧聊天检查为本次新运行。
- 真实应用内浏览器：先独立登录合成preview_user，再打开BrowserAccountLogin实际生成的/client/?request，显示账号/100000额度及确认按钮；点击后独立browser-result.json读回preview_user与returned=true。另一个全新测试服务从未登录个人页自动跳到带相同request的/auth/desktop，登录后也读回returned=true并返回/client/。两种路径均实际完成回环回传，没有生产凭据或账号写入。
- 实际网页及WPF像素已查看。沿用系统字体、浅色层级、真实额度、明确的单个连接动作和禁用/错误状态；WPF保留深色既有样式，等待文案完整。390宽度document.clientWidth与scrollWidth均375，确认按钮完整，无横向溢出，临时viewport已恢复。按ios-hig-design及avoid-ai-design适用原则复查，没有新增模板装饰或前端依赖；不使用Apple专用API/评分。实际浏览器为Codex应用内浏览器，不把默认浏览器安装/焦点行为或其他设备标为已验收。
- client.js语法检查、git diff空白检查通过；框架包、Linux自包含Gateway及Windows单文件Release发布成功。真实生产HTTP8项检查通过：health、个人页/确认脚本、匿名会话401、绑定个人页/登录注册页、确认无Origin403及匿名确认401。已在真实生产浏览器查看/client/未登录进入登录页并保留注册入口。

持久证据在`artifacts/evidence/client-entry/`：gateway-results.json（270）、app/exe的connection/closed.json及WPF PNG、client-confirm/390窄屏/匿名登录/回传/生产入口PNG、两份browser-result.json、production-http.json、desktop-deployment.json和server-deployment.json。生成文件不提交；测试临时服务和缓存已清理。

## 解耦复查

**通过；检查范围为新增入口、网页确认及直接调用链。** 对照[现有契约](plans/aurora-browser-login.md)阅读最终diff及MainWindow/App调用：Protocol只校验并组合个人页URI，Desktop仍拥有五分钟listener/state/verifier和finally关闭。ClientAccess的内部CommandIdentity只从有效Cookie/CSRF读取Id/Revision；BrowserLoginSite只组装端点，BrowserLoginStore在独立内存事务锁内重验账号并复用Publish，原Exchange仍校验S256并先消费后签发。HTTP请求体不能覆盖账号身份、额度或回调；没有在Protocol增加服务器会话实现，没有Core/Engine/工具的反向依赖。

网页只拥有显示、加载和确认状态，刷新/确认期间禁用冲突操作，不存Bearer。MainWindow仍先候选、原子保存、后发布；原生取消/关闭和晚结果控制没有改动，22项窗口检查及270项网络检查提供失败清理证据。HTTP/浏览器/时间注入入口保持，两个实际浏览器回传提供运行证据；解耦结论依据职责、调用方向和生命周期复查，非仅凭测试通过。

本次没有新架构保留项。此前已记录的网络中断时未采用凭据尽力撤销、注册跨两个文件崩溃可能留零额度孤项仍见[注册基线](browser-login-verification.md#解耦复查)，不声称分布式回滚保证。

## 正式发布

网关当前`aurora-gateway-upload-client-entry-20261013-a42b`，active/health ok，只监听服务器127.0.0.1:5284。Gateway/Protocol/Core摘要与Linux候选逐项一致，provider.json及tokens.json部署前后保持；部署时accounts.json仍不存在。原80/443与SSH隧道入口保持。

正式Aurora PID26580正常关闭，更新完整候选9个发布文件（含所有依赖/deps）并启动PID31920；候选摘要逐项一致。更新了正式单文件`artifacts/exe/Aurora.exe`，165900581字节，SHA256 `d1b1d855b7cf4d9617cb72415bc54f7091fbc2679224d695dcd2cf1a9c7dc7b6`。旧完整包/单文件备份在`artifacts/backups/pre-client-entry-20261013-a42b/`；候选为artifacts/client-entry-app、client-entry-exe及client-entry-gateway。本机外观、聊天、偏好、语义上下文及网关配置的存在状态和字节摘要保持。

未代用户注册生产账号，服务器仍未配置供应商Key，真实模型调用不属于本次已验证结果。网页连接确认/匿名登录的真实回传使用隔离合成账号；生产账号可由用户自行登录或注册0 Token账号。
