# 更新后的登录保留 · 2026-10-15

旧客户端将官方SSH隧道入口（HTTP localhost/127.0.0.1/[::1]:5284根路径）或旧IP HTTPS根入口持久化；更新后GatewaySettings.Load仍原样使用旧地址。隧道关闭时请求被拒绝，重新登录则因使用PublishedEndpoint恢复。当前本机已保存域名入口，原DPAPI会话对线上/v1/token验证返回200；不能据此断言先前所有“未返回可执行计划”都由地址造成。

GatewaySettings只在读取时将以上已知官方入口解析为当前PublishedEndpoint，保留令牌、用户名和会话到期时间，不重写凭据文件，不发起浏览器登录。其他端口、子路径和自定义服务器保持。服务端仍在线验证身份；过期、撤销、密码/角色变更不绕过，不续期失效会话。

GatewayStreaming为login_failed/space_identity返回明确的重新连接提示，为space_unavailable提示稍后重试；未知错误仍用封闭通用提示，不回显服务器内容、不重试可能计费的计划。

验证入口（在仓库根目录，输出选独立新目录）：

```powershell
rtk proxy dotnet run --project win/tests/ClearDesk.GatewayChecks --artifacts-path <构建缓存> -- --login-retention <证据目录>
rtk proxy dotnet <ClearDesk.GatewayChecks.dll> --space <独立证据目录>
rtk proxy dotnet <ClearDesk.GatewayChecks.dll> --streaming <独立证据目录>
```

专项26项通过；修复前在旧隧道入口恢复断言失败，修复后通过。统一账号37项通过，新增网关AccountStore重建后原桌面会话仍验证成功；密码重置、角色变更、账号删除及身份服务离线继续拒绝。流式24项通过。模拟身份/供应商；线上只读验证不调用模型、不输出凭据。

解耦复查通过，限Settings.Load→GatewayValidation/DPAPI、Protocol流式错误及启动/模式/连接读取调用链：兼容映射由Settings拥有，Load无写入；Protocol不依赖桌面登录或工具，不新增共享状态、重试或生命周期资源。账号与账本、安装器、恢复内核不变。

候选、main复验及本机安装证据保存于`artifacts/login-retention/`；正式交付状态以其中candidate.json、validated.json和local-install.json实际回执为准。此次不发布服务器更新包。
