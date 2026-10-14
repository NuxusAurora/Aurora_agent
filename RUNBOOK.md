# Aurora 工作区

Windows 与 Mac 是独立版本，文件夹平级：

- [Windows 多模型后台配置](win/docs/model-routing-verification.md)：生产使用入口、兼容契约、部署回执与隔离复验命令。
- [win/RUNBOOK.md](win/RUNBOOK.md)：原 Windows WPF项目，源码/脚本/构建/启动都移入 win/。
- [mac/RUNBOOK.md](mac/RUNBOOK.md)：独立 Mac 客户端、Mac 网关、检查与双架构打包。

Git 根目录为当前目录。两版本不互相引用源码或运行数据。Windows 启动入口为 `win/启动Aurora.cmd`，Mac 应用包为 `mac/artifacts/Aurora-mac-arm64.zip` 或 `Aurora-mac-x64.zip`。

## 更新发布

Windows release托管在111.229.103.70；1.0.5客户端默认直连公网HTTPS，发布/维护复用既有SSH；仅点击「更多功能→更新」才更新，登录不触发检查或下载。源码`origin`仍为Aurora_agent。Mac本轮未修改。

| 发布分支 | 平台 | 版本标签 | 更新产物 |
| --- | --- | --- | --- |
| 服务器 | Windows | `v<主版本>.<次版本>.<修订>` | `/opt/aurora-updates/windows/<版本>/Aurora-win-x64.exe`及`latest.json` |
| `mac` | Mac | `mac-v<主版本>.<次版本>.<修订>` | `Aurora-mac-arm64.zip` / `Aurora-mac-x64.zip` |

默认采用[服务器发布与旧版更新验收流程](win/docs/server-release-workflow.md)：

1. 从已完成并验证的源码构建递增版本，候选与证据保存在`win/artifacts/client-updates/<版本>-<唯一标识>/`，不覆盖本机现用完整包或单文件。
2. 上传版本包、latest.json及部署脚本至独立服务器目录，通过`win/scripts/server/deploy-client-updates.sh`检查、安装及原子发布。
3. 后续更新推送并取得部署成功回执即可完成，无需额外回传确认；发布后保留本机现用程序和进程，不执行本机安装或重启。完成依据及失败处理见服务器流程第5节。
4. 用户手动点击旧版「更多功能→更新」，再点「安装并重启」验收下载、安装与数据保留。源码继续推送源码仓库；推送或上传失败保留产物并报告，不自动重试。Mac旧发布分支本轮不改。

Windows 1.0.5更新检查固定使用`https://111.229.103.70/updates/windows/latest.json`，与登录配置分离、不依赖用户SSH隧道；登录窗口隐藏地址并默认同一公网HTTPS服务器。清单含版本、大小、SHA-256和受约束的相对下载路径，不发送账号凭据、不查询GitHub。经用户2026-10-14授权，现有IP HTTPS 443增加静态更新及受限登录/API路由，管理员入口保持仅限本机；既有health/ws及其他站点路由保留。回环5284继续兼容旧版及维护，业务进程仍在5286回环运行。验证、配套部署与旧版首次升级限制见[公网连接验证](win/docs/public-https-verification.md)。

历史：2026-10-13曾初始化GitHub发布仓库的`main`、`mac`说明分支（28641187002832701f533fb3f74dc4c94aac6ab1），并发布Windows 1.0.1；该历史版本保留。随后按用户最新要求，Windows 1.0.2改为自有服务器发布，客户端不再查询GitHub。服务器实际下载与校验已通过，Mac本轮未调整。
