# 服务器构建清理

2026-10-14，用户授权清理过时构建，并要求以后删除旧构建。服务器为 `111.229.103.70`；在 `/var/lock/aurora-release.lock` 下执行，未重启服务。

删除16个过时网关 releases、Windows 1.0.2/1.0.3 更新包，以及11项已完成发布的上传目录/压缩包，文件总大小3322820308字节（约3.10 GiB）。逐项服务器回执：`/var/backups/aurora-gateway/server-cleanup-20261014.json`，root/0600，状态 verified。

保留网关 current `aurora-gateway-upload-prompt-trim-20261014-32b7072`，及最新备份 previous-release.txt 引用的 `aurora-gateway-upload-desktop-organize-20261013-6b17-v104`。保留 Windows 最新1.0.4包和 latest.json、全部受保护回滚备份、小型历史验收证据。其他业务未纳入清理。

删除后当前进程仍为PID3455670，实际可执行路径/current一致，health=ok；最新包SHA-256符合清单。credentials.env、accounts.json、tokens.json、provider.json及更新清单/包前后摘要一致。删除目标全部不存在。

更早发布记录中的旧 releases 与服务器上传副本路径只代表历史，不能再直接用于回退。当前可立即回退的上一网关如上；旧备份不自动恢复构建文件。后续每次成功发布的清理要求集中在 [服务器发布流程](server-release-workflow.md#发布验收后清理旧构建)。
