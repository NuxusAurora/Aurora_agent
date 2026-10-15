# Windows 正式版 2.0

版本号为 2.0.0，包含已验收的 Pro 项目/多会话、右上角头像、Light 高度与头像裁切修复、Pro 图标点击一圈动画。仅发布 Windows 客户端，不更改网关业务或 Mac。

源码 `824e9644efade4745a12573fc0cbe2882f884427` 已正常推送 origin/main。从该 main 提交的干净源码快照构建完整自包含单文件，产品版本 2.0.0，大小 216757534 字节，SHA-256 `baa6fdbbc7fc0dc981da6a53a396241ae13668a9fb1dac48e92695eb7ff03a2e`。

最终候选通过 47 项项目 WPF、51 项菜单/更新契约和 23 项安装助手检查。更新探针原先把未来版本硬编码为 2.0.0，本次仅将其测试数据改为高于当前主版本并同步预期文案；产品更新器行为未变。候选与 JSON/PNG 证据、基线、上传包和部署回执位于 `win/artifacts/client-updates/2-0-0-formal-20261015/`（本地生成物不提交），最终包在 `final-exe/Aurora.exe`。

部署固定入口 `/usr/local/sbin/aurora-deploy-windows` 返回 exit 0，`published_version=2.0.0`。公开包为 `https://nuxusaurora.cn/updates/windows/2.0.0/Aurora-win-x64.exe`；清单为 `https://nuxusaurora.cn/updates/windows/latest.json`。受保护备份为 `/var/backups/aurora-updates/aurora-client-update-2-0-0-formal-20261015`。脚本校验包摘要、健康与新清单成功，网关业务二进制、其他 Nginx 配置及网关数据摘要保持；自动清理验证通过，保留 2.0.0 和上一版 1.0.10，删除 1.0.9。

本机正式进程 PID 3700 保持运行，未代点更新或安装；用户通过「更多功能→更新」获取。服务器成功回执作为发布完成依据，未额外重复下载或索取确认。
