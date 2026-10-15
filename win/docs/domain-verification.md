# 域名入口（2026-10-14）

Windows 公网登录和更新统一使用 `https://nuxusaurora.cn/`。DNS A记录已实际解析到原服务器111.229.103.70；独立Nginx站点 `scripts/server/aurora-domain.conf` 负责域名TLS并转发既有5286回环业务。根路径跳转 `/client/`，管理员及其他路径不对公网开放。原IP入口保留供旧客户端手动升级；现有账号、额度与供应商配置不迁移。

服务器站点为 `/etc/nginx/sites-available/aurora-domain.conf`，通过同名sites-enabled链接启用；证书位于 `/etc/letsencrypt/live/nuxusaurora.cn/`，到期2027-01-13，Certbot已配置自动续期及Nginx检查/reload钩子。旧站点和网关二进制未修改。

验证：Nginx语法检查通过；本机标准TLS校验通过，域名更新清单和GET登录页200，管理员404。HEAD登录被既有来源检查拒绝403，不代表GET失败。客户端登录与更新的默认常量分别由GatewaySettings与ClientUpdates持有，仍使用现有验证、原子保存与同源下载约束。已保存的旧连接保持，重新登录成功后保存域名地址。

解耦复查：本次地址常量及独立TLS站点沿用原边界，无新共享状态或反向依赖；账号持久化、更新取消/清理和网关鉴权不变。客户端1.0.9发布验证结果待补充；不代用户安装或重启现用程序。
