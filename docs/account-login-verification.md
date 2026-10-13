# Aurora用户名密码登录 · 2026-10-13

后续用户确认两端均改，管理员网站密码登录/角色/首次设置已补齐，当前说明见[两端登录验证](admin-password-login-verification.md)。下方记录本单元当时的客户端范围与证据。

桌面客户端的「令牌」入口改为「账号」：填写服务器地址、用户名和密码，登录成功后立即用于下一次请求。管理网站新增「用户账号」，可创建、重置密码、停用或启用账号。管理员网站的既有SSH一次性票据登录保持；本次按桌面客户端登录实施，未设置默认生产账号或密码。

## 使用与实现

双击根目录`打开Aurora管理.cmd`，在「用户账号」→「创建账号」自行填写用户名和密码，关联现有`aurora-self`额度；若没有可用额度，先在「访问令牌」创建。每份额度只绑定一个账号，绑定不重置已有用量。用户名为3至32位英文字母、数字、点、下划线或连字符，统一小写；密码为10至128个字符。

桌面点击Aurora标志展开聊天，顶部点「账号」，或右键标志→「账号登录…」。当前自用地址为`http://127.0.0.1:5284/`，需SSH隧道；公网地址必须HTTPS。登录仅认证和查询额度，不调用模型、不收费。此设备保存加密登录状态，密码不保存；关闭、成功和失败均清空密码输入。「退出登录」先撤销当前服务器凭据，再删除本机连接配置；若撤销成功而本机清理失败，明确提示。聊天、组件和档位保留。

`AccountStore.cs`独立保存版本1的`accounts.json`，使用ASP.NET Identity V3随机盐PBKDF2密码哈希（210000次），只保存随机登录凭据的SHA256哈希；文件原子写入，Linux写入时限制服务账户读写。生产账号文件尚未创建，未声称实际账号文件权限已验收。密码哈希格式与可升级验证采用[Microsoft PasswordHasherOptions](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.passwordhasheroptions?view=aspnetcore-10.0)机制。

登录凭据最多30天且不超过关联额度有效期，每账号最多5份，重启恢复；退出只撤销当前凭据，重置密码或停用撤销全部。连续5次错误密码锁定5分钟，真实TCP来源每5分钟最多20次，全服务100次；不信任转发头。登录请求4KiB上限，本机HTTP同时要求真实回环来源和回环Host，有Origin时必须同源；未知账号、错误密码和停用返回统一错误。服务启动验证账号文件，损坏不重置密码或清空账号。

源文件：Protocol的`AccountProtocol.cs`负责契约和有界HTTP；Gateway的`AccountStore.cs`负责账号/凭据，`Program.cs`负责传输/认证组合，`TokenLedger.cs`仍独立负责额度，`GatewayEngine.cs`只接收受信任账本身份。Desktop的`GatewayConnectionWindow.xaml(.cs)`负责可取消输入和反馈，`GatewaySettings.cs`用CurrentUser DPAPI及同目录原子配置保存凭据、用户名和有效期，`MainWindow.GatewayConnection.cs`继续先构造候选、保存成功后发布规划器。账号信息和密码不进入聊天、规划器上下文或模型工具参数。旧令牌HTTP/脚本配置保留兼容；新GUI不输入原始令牌。

## 实际验证

- Release桌面完整发布、Linux x64自包含完整发布通过，无构建警告或错误。
- `ClearDesk.GatewayChecks`共151项通过：真实本机HTTP登录、统一拒绝、限流/锁定、退出/重置/停用、最多5会话、到期/重启、密码及凭据非明文持久化、已有额度/供应商计量共用、旧令牌兼容、管理Cookie/Origin/CSRF和既有原生工具回路。模型使用替换供应商，不冒充真实DeepSeek调用。
- `Aurora.exe --connection-smoke`30项通过：必填/传输预检、用户名密码提交、实际返回额度、DPAPI恢复、保存失败保持原连接、晚响应/关闭取消、退出、无密码落盘、损坏/旧配置及忙碌禁用。关闭回执确认窗口销毁且密码清空。
- 聊天/输入/开合及light/pro回归通过，93个可见区域帧保持固定原生范围；原生桌面工具/操作确认27项通过。此次未改Core或工具实现。
- 实际WPF登录空状态、保存状态、聊天账号入口已查看；Chrome实际空账号/创建表单、合成账号列表/重置表单已查看，无JavaScript错误，未在浏览器输入或提交真实凭据。采用系统字体、明确字段标签/焦点、现有深浅色层级及可滚动内容，沿用既有设计，未增加装饰性卡片。构建不作为视觉证明。

检查命令（独立输出目录，不写正式配置）：

```powershell
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <独立构建目录> -- <独立检查目录>
rtk proxy <完整发布>/Aurora.exe --connection-smoke <独立检查目录>
rtk proxy <完整发布>/Aurora.exe --message-smoke <独立检查目录>
rtk proxy <完整发布>/Aurora.exe --variant-smoke <独立检查目录>
rtk proxy <完整发布>/Aurora.exe --native-tools-smoke <独立检查目录>
```

验证凭据均为独立测试合成数据。唯一构建中断由自有网站预览进程锁定检查DLL引起；关闭预览并将后续预览运行时隔离后，完整151项检查通过。证据在`artifacts/evidence/account-login/`，包括gateway-results、connection/closed、聊天/档位/工具回执、empty/saved/entry.png和Chrome预览图片，不提交生成文件。

## 解耦与部署

解耦复查：**通过（本次登录及直接调用链）**。对照[前置契约](plans/aurora-account-login.md)检查最终diff和认证→账本→Engine、窗口→MainWindow→配置→Planner路径：AccountStore不依赖UI、供应商或工具；Engine不接收密码/账号窗口；客户端HttpClient/取消源归登录窗口，关闭取消且晚响应不能切换；配置原子保存成功前不替换当前规划器。Core、桌面组件、聊天和工具确认没有反向账号依赖。必要的AccountStore→TokenLedger依赖负责有效额度解析，旧Bearer API继续兼容；本次不清理历史命名。主代理代码复查未留下本次范围内的可执行缺陷；功能测试结论与结构检查分别成立。

服务器不可变发布为`aurora-gateway-upload-account-20261013-b4d9`，服务active、health ok；实际部署DLL摘要与已验证候选一致，provider.json和tokens.json摘要保持。通过重新建立的SSH隧道向真实部署提交未知合成账号，得到401/login_failed，未创建生产账号。服务器仍仅回环5284，未修改80/443，provider_configured=false，真实DeepSeek仍待用户安全输入Key。

正常关闭旧正式进程16756，备份完整包到`artifacts/backups/pre-account-login-20261013-b4d9/`，部署完整13文件并重启39736。新进程实际可见且挂载`ClearDesk.DesktopHost`；聊天、组件、档位、上下文和连接文件部署前后摘要一致，本机gateway.json仍未启用。候选另保存在`artifacts/account-login-app/`，正式入口仍为`启动Aurora.cmd`。部署回执为deployment.json/server-deployment.json。没有真实账号可验证其生产登录成功，也没有供应商Key可验证真实模型调用；这些限制不由合成验收替代。
