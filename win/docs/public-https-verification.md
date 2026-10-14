# 公网更新与默认登录（2026-10-14）

## 当前状态

原失败已复现：本机无5284监听，更新器访问回环地址失败；服务器回环清单与服务正常。用户明确授权现有IP HTTPS 443新增静态更新路径及公网登录/API配套部署，管理员入口仍仅限本机。服务器已发布1.0.5与配套网关；本机现用包仍为1.0.2/PID20924，摘要与进程保持，不自动安装或重启。为旧版首次手动升级恢复现有SSH隧道，旧版已可读取1.0.5清单；新客户端登录/更新不使用该隧道。

## 实现与验证

- `ClientUpdates.DefaultServer`固定为`https://111.229.103.70/`；App不再把登录服务器配置注入更新窗口。只在「更多功能→更新」检查，大小/摘要/PE/x64/产品版本/完整单文件与取消清理保持。
- 登录窗口移除服务器地址字段，账号/API key登录均使用`GatewaySettings.PublishedEndpoint`。保留原连接直至新连接验证并原子保存成功；旧保存配置仍可读，用户下次成功登录后保存公网地址，不强行迁移或撤销原凭据。
- 网关仅信任即时回环代理的`X-Forwarded-For`/`X-Forwarded-Proto`，限制一跳且要求成对。公网Nginx替换这两个头，固定Host，仅允许auth/client和所需v1路由；不转发admin及其他网关路径，既有IP health/ws路由保留。
- main源码快照网关424项检查通过（模拟模型），含公网HTTPS登录代理、外部来源管理员拒绝及原跨站检查；正式1.0.5包登录46项、菜单/更新34项及独立安装助手23项通过。实际渲染API key页无地址字段、布局和按钮完整。
- 实际公网HTTPS清单/登录页/脚本/个人页200，未认证token401、admin及非更新文件路径404、跨站登录403、无效桌面登录起始请求400。1.0.4完整公网HTTPS下载通过生产更新适配器的大小/摘要/PE/x64/产品版本/单文件校验；1.0.5公网清单和包响应长度正常，完整服务器包经SCP读回后通过同一生产校验，未触发安装。
- IP证书现有效期至2026-10-17，Certbot续期timer启用，已存在renew_hook检查并reload Nginx，最近执行成功；不据此保证未来网络或续期永远成功。

## 运行与发布

独立Nginx片段位于`scripts/server/aurora-public-updates.conf`和`aurora-public-client.conf`。`install-public-https.py <独立上传目录>`仅接受`/home/ubuntu/aurora-public-https-*`，校验package.sha256，共用发布锁，备份实际IP站点与片段，语法通过才reload；失败恢复配置。Nginx reload后读回重试仅用于等待旧worker退出。

源码提交`0650121`已在main快照复验并推送Aurora_agent。客户端从该快照独立构建，网关先部署再启用公网登录路由，随后发布1.0.5清单。候选/证据保存在`artifacts/client-updates/1-0-5-public-https/`；包167896764字节，SHA-256 `6be0112db995648299217fbcc5b72d6044896b6d5e01fa02511dd3562939d95b`。

网关当前`/opt/aurora-gateway/releases/aurora-gateway-upload-public-https-20261014-0650121`，上一版prompt-trim保留；受保护备份在`/var/backups/aurora-gateway/aurora-gateway-upload-public-https-20261014-0650121`。公网配置备份在`/var/backups/aurora-updates/aurora-public-https-20261014-0650121`；清单/回执备份在`/var/backups/aurora-updates/aurora-client-update-1-0-5-public-https-0650121`。本次网关部署账号/账本/配置保留，客户端发布未再改动网关业务二进制。

验收后共用发布锁清理：Windows只保留1.0.5（1.0.4已无下载/任务依赖）；网关保留当前及上一版，删除更旧版本；清理自己的上传目录和压缩包，受保护备份及本地候选/必要证据保留。清理后服务健康、当前包摘要及数据摘要检查通过，删除路径与保留项见`evidence/server-cleanup.json`。发布前两次前置检查停止分别因重复取得自身锁和缺少prune-releases.py，未写入版本；补齐同提交完整上传包后实际发布成功，未覆盖已有版本。

## 解耦复查

通过，检查`0650121`任务diff及更新窗口→更新适配器→安装交接、登录窗口→既有验证/存储调用链。更新与登录地址各自归属明确，不共享凭据；Core不依赖WPF或代理配置。可信代理识别在网关组合入口、认证前处理，管理员检查使用真实来源；取消、失败保留连接和迟到结果拒绝沿用原契约。代码与Nginx白名单复查未发现可处理缺陷，功能测试与结构结论分别成立。代理契约参考[ASP.NET Core官方文档](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)。

## 待验收

本机现用旧版仍依赖SSH，已恢复本机兼容连接，可由用户点击「更多功能→更新→安装并重启」安装1.0.5；新安装用户也可获得服务器最新完整包。实际账号浏览器授权回到桌面及现用安装待用户验收，不代点安装。成功重新登录后保存公网地址，未强行迁移旧凭据。网络、服务器、证书续期仍是实际可用性的依赖，不声称任何时刻绝对可用。
