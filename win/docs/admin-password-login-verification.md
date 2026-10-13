# Aurora客户端与管理员网站账号登录 · 2026-10-13

用户明确要求两端均使用用户名密码。客户端登录已完成；本次管理员网站增加同一AccountStore的管理员角色和密码登录，正常打开网站不再用SSH票据自动进入管理界面。

## 使用

双击`打开Aurora管理.cmd`建立既有SSH隧道并打开网站。当前生产没有账号，首次打开显示受本机SSH授权的「设置首位管理员」，由使用者自行填写用户名和密码；没有默认密码。授权10分钟有效，超时重新运行入口。之后打开网站显示普通用户名/密码登录，或恢复当前8小时有效会话；退出或网关重启后重新登录。

首次管理员仅有网站权限。在「用户账号」找到自己的账号，点「关联额度」选择已有`aurora-self`额度，就可用同一用户名和密码登录客户端。关联保留额度、档位、有效期及历史用量，已绑定账号不更换额度。其他账号创建时可显式勾选「允许登录管理网站」，也可授予/取消管理员权限；普通客户端账号不能登录管理网站。管理员可以不关联桌面额度，其网站权限不受桌面额度到期或撤销影响。最后一位启用管理员不可停用或降权。

账号密码只存ASP.NET Identity哈希；旧版本1账号文件新增角色/认证版本默认非管理员/0，不自动升级权限。重置密码、停用、改变角色会撤销已有桌面凭据，并使旧网页Cookie在下一次请求失效。客户端DPAPI配置和登录协议主体保持兼容。旧可信本机Bearer管理脚本仍可维护服务器；它不作为新网页登录，不进入浏览器持久存储。

## 实现与边界

- `AccountStore.cs`拥有共享密码、锁定、管理员标记、认证版本和额度关联命令；不依赖网站会话、供应商或工具。
- `AdminAccess.cs`拥有8小时内存Cookie/CSRF及10分钟首次设置Cookie，每次查询AccountStore的身份/版本，重启不恢复Cookie。HttpOnly、SameSite=Strict、/admin路径、真实回环来源/Host、Origin和CSRF要求保持。
- 30秒一次性SSH票据只在无管理员时签发，兑换后只允许首次设置/会话/退出，不能读取密钥、账本或账号；设置成功后轮换Cookie进入已验证的管理员身份。已有管理员后，票据入口关闭；普通未登录页面不能注册管理员。
- `AdminSite.cs`组合登录/首次设置/账号命令；Protocol的`AccountProtocol.cs`只定义账号契约，Engine继续只接收账本身份。网站HTML/CSS/JS内嵌；输入、错误、禁用/忙碌、退出及首次设置状态清晰，不记录密码。`gateway.ps1 -Action Admin`查询设置状态，只在首次授权设置，否则打开普通登录页面。

## 实际验证

`ClearDesk.GatewayChecks`共186项通过，包含既有客户端/额度/原生工具回路及新增管理员密码验证：正确/错误密码、普通账号拒绝、Cookie/Origin/CSRF、本机来源、首次票据单次/到期/权限限制、已初始化禁止自动票据登录、首位管理员原子创建、最后管理员保护、密码重置/停用/降权立即失效、持久角色/密码恢复、服务重启会话失效、旧文件默认非管理员、同一密码登录两端并保留9 token既有用量、无效额度返回输入错误和禁止替换额度。替换供应商，不声称真实DeepSeek调用。

Release检查构建和Linux x64自包含发布通过，零警告/错误；JavaScript及PowerShell解析通过。实际Chrome检查了错误密码清空、成功登录、退出、账号角色、首次设置、创建/额度表单，以及390宽度登录和额度表单；窄屏无页面横向溢出，关闭按钮保持完整词语，沿用系统字体/既有浅色层级、明确标签/焦点和克制布局。凭据均为独立测试合成数据；没有在浏览器提交新生产密码或创建生产账号。

实际预览发现首次设置期间20秒刷新会误请求管理数据而切回登录；修复为首次设置不运行管理刷新。修复后保持页面超过刷新周期，仍显示首次设置且可填写，无JavaScript错误。浏览器原生截图接口在窄屏偶发超时，聚焦页面后用已提供的tab截图接口取得实际390宽度图片；不以DOM或编译代替像素验收。

证据在`artifacts/evidence/admin-login/`：gateway-results.json、server-candidate/server-deployment.json、普通登录/错误/退出、首用保留状态、账号/创建及窄屏关联额度图片，不提交生成文件。检查命令：

```powershell
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <独立构建目录> -- <独立检查目录>
rtk proxy node --check src/Aurora.Gateway/Admin/app.js
rtk proxy powershell -NoProfile -File scripts/gateway.ps1 -Action Connect
rtk proxy powershell -NoProfile -File scripts/gateway.ps1 -Action Admin
```

## 解耦与部署

解耦复查：**通过，本次账号/网站直接调用链**。对照[前置约定](plans/aurora-admin-login.md)追踪AdminAccess→AccountStore、账号→TokenLedger、AdminSite组合与页面/脚本状态：密码及角色只在AccountStore，Cookie仅AdminAccess，认证版本提供只读失效检查，无反向回调或共享可变领域状态。限流/时间仍可替换，首次设置和账号写入由同一原子账号提交保护；旧字段按默认值兼容。Core、Desktop UI/配置和工具未更改；网站移除不改变客户端登录及规划。必要的账号→账本关系只验证真实额度，不让管理会话参与结算。主代理最终代码复查没有本次范围内的未修复缺陷；功能验证与结构结论分别成立。

服务器发布`aurora-gateway-upload-admin-login-20261013-d8c1`，active/health ok，Gateway/Protocol/Core摘要匹配完整候选；provider.json/tokens.json摘要保持，accounts.json尚未创建。真实HTTP已部署用户名/密码表单，未登录session、错误管理员登录和错误客户端登录均401；旧管理脚本解析、实际首次设置打开请求通过。验证前本机隧道已断开，使用既有Connect入口重建后全部部署检查通过；未修改服务器80/443。默认浏览器打开由Windows接受，但它不在当前浏览器工具可见范围，未把脚本回执当作生产页面像素验收。实际页面预览用已核对的候选独立服务完成。

正式桌面39736/完整包继续使用上一单元，HTTP登录结果保持兼容；未更新客户端程序集或正式配置。当前仍没有生产管理员、DeepSeek Key或实际账号登录可验证；使用者自行首次设置并关联额度后才能启用桌面。安全输入说明见[网关手册](gateway-runbook.md)，历史客户端/WPF证据见[客户端账号验证](account-login-verification.md)。
