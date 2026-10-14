# Aurora 工作区

Windows 与 Mac 是独立版本，文件夹平级：

- [win/RUNBOOK.md](win/RUNBOOK.md)：原 Windows WPF项目，源码/脚本/构建/启动都移入 win/。
- [mac/RUNBOOK.md](mac/RUNBOOK.md)：独立 Mac 客户端、Mac 网关、检查与双架构打包。

Git 根目录为当前目录。两版本不互相引用源码或运行数据。Windows 启动入口为 `win/启动Aurora.cmd`，Mac 应用包为 `mac/artifacts/Aurora-mac-arm64.zip` 或 `Aurora-mac-x64.zip`。

## 更新发布

用户最新选择Windows release托管在111.229.103.70，复用既有SSH隧道；仅点击「更多功能→更新」才更新，登录不触发检查或下载。源码`origin`仍为Aurora_agent。Mac本轮未修改。

| 发布分支 | 平台 | 版本标签 | 更新产物 |
| --- | --- | --- | --- |
| 服务器 | Windows | `v<主版本>.<次版本>.<修订>` | `/opt/aurora-updates/windows/<版本>/Aurora-win-x64.exe`及`latest.json` |
| `mac` | Mac | `mac-v<主版本>.<次版本>.<修订>` | `Aurora-mac-arm64.zip` / `Aurora-mac-x64.zip` |

1. 按Windows RUNBOOK构建与验收，确认版本号、完整单文件及SHA-256，本地产物保留在win/artifacts/。
2. 上传版本包、latest.json及部署脚本至独立服务器目录，通过`scripts/server/deploy-client-updates.sh`检查、安装及原子发布。
3. 从现有SSH隧道读回清单、版本包大小和摘要，验证旧版本可获得新版、当前版本显示已是最新。源码继续推送源码仓库。
4. 推送或上传失败保留本地产物并报告，不自动重试。Mac旧发布分支本轮不改。

Windows更新检查使用`http://127.0.0.1:5284/updates/windows/latest.json`，或已保存的服务器地址同一路径。清单含版本、大小、SHA-256和受约束的相对下载路径；不发送账号凭据，不查询GitHub。独立Nginx回环入口在5284同时提供静态更新及原网关反向代理，原业务进程在5286回环运行，80/443配置保持。上传验摘要后原子替换latest.json；实际发布、验证及回退集中见[更多功能与更新](win/docs/more-functions-verification.md)。

2026-10-13 已初始化更新仓库的发布说明及 `main`、`mac` 分支，初始提交为 `28641187002832701f533fb3f74dc4c94aac6ab1`；本次未上传客户端更新包。正在开发的 `win/src/ClearDesk.Desktop/ClientUpdates.cs` 仍引用 `NuxusAurora/Aurora_agent`，该任务接续时应改为 `NuxusAurora/Aurora_release` 并验证上述平台约定；本次文档任务未修改该候选源码。
