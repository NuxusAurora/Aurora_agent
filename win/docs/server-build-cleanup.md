# 服务器构建清理

## 域名上线后的再次清理（2026-10-14）

用户明确授权检查并清理服务器旧构建和无用包。共用发布锁下核对current链接、进程exe/cwd/fd/maps占用和正式更新包摘要，删除8个已完成上传目录（客户端1.0.6/1.0.8/1.0.9、Pro网关、4次主页上传）及2个失败/已替代主页候选；共797954289字节，约761MiB。回执 `/var/backups/nuxus-homepage/server-cleanup-domain-20261014.json`，status=verified。

保留Windows1.0.9和回退1.0.8、当前及回退网关、当前主页v16-04及回退v16-03、v9素材来源、Mac运行目录、其他业务/旧来源压缩包、数据库/账号/密钥/证书及受保护备份。未清理来源或依赖不明确的文件，未卸载系统软件包。磁盘使用从8.7G降到8.0G，可用40G；当前首页/前端JS/Windows清单及安装包/网关JSON数据前后摘要保持，Nginx检查、四服务active和线上首页/门户session/更新清单检查通过，未重启服务。

2026-10-14，用户授权清理过时构建，并要求以后删除旧构建。服务器为 `111.229.103.70`；在 `/var/lock/aurora-release.lock` 下执行，未重启服务。

删除16个过时网关 releases、Windows 1.0.2/1.0.3 更新包，以及11项已完成发布的上传目录/压缩包，文件总大小3322820308字节（约3.10 GiB）。逐项服务器回执：`/var/backups/aurora-gateway/server-cleanup-20261014.json`，root/0600，状态 verified。

保留网关 current `aurora-gateway-upload-prompt-trim-20261014-32b7072`，及最新备份 previous-release.txt 引用的 `aurora-gateway-upload-desktop-organize-20261013-6b17-v104`。保留 Windows 最新1.0.4包和 latest.json、全部受保护回滚备份、小型历史验收证据。其他业务未纳入清理。

删除后当前进程仍为PID3455670，实际可执行路径/current一致，health=ok；最新包SHA-256符合清单。credentials.env、accounts.json、tokens.json、provider.json及更新清单/包前后摘要一致。删除目标全部不存在。

更早发布记录中的旧 releases 与服务器上传副本路径只代表历史，不能再直接用于回退。当前可立即回退的上一网关如上；旧备份不自动恢复构建文件。后续每次成功发布的清理要求集中在 [服务器发布流程](server-release-workflow.md#发布验收后清理旧构建)。

## 发布脚本自动清理接入

2026-10-14新增 `scripts/server/prune-releases.py`，由网关和Windows客户端部署入口在既有服务器验收成功、解除回滚trap后调用。两入口自行持有发布锁；上传模块须纳入包摘要。网关保留新current与发布前current；客户端保留新版本与发布前清单版本（首次发布只保留新版本）。这是后续策略调整，之前已清掉的1.0.3没有自动重建。

清理只管理直接版本子目录，备份及账号/账本数据不属于其输入；拒绝符号链接、缺失回滚版本及进程exe/cwd/fd/maps占用。清理失败不回滚成功发布，退出码2，回执保存在本次备份的cleanup.json。清理与部署之间无反向依赖，解耦复查通过；依赖Linux proc与文件系统，测试以隔离目录替换。

Linux隔离测试6项通过，两个脚本bash -n通过；测试临时目录已自动清除。未执行真实生产发布或重启；下一次上传必须使用新版脚本及清理模块，历史包不会自动获得此能力。

## 服务器工具同步

2026-10-14将工具提交e06dea5的两个发布脚本及清理模块安装至 `/opt/aurora-deploy/e06dea5`，current原子指向该目录；新增 `/usr/local/sbin/aurora-deploy-gateway` 和 `aurora-deploy-windows` 固定入口，后续命令已更新至[发布流程](server-release-workflow.md#服务器固定发布入口)。同步在发布锁下执行，三个服务器文件SHA-256与本地一致，两个发布脚本和两个入口bash -n通过，6项隔离清理测试通过且临时目录已清理。current网关、服务PID3455670及更新清单前后保持；没有执行应用发布或重启。服务器摘要记录在工具目录SHA256SUMS。
