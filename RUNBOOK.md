# Aurora 工作区

Windows 与 Mac 是独立版本，文件夹平级：

- [win/RUNBOOK.md](win/RUNBOOK.md)：原 Windows WPF项目，源码/脚本/构建/启动都移入 win/。
- [mac/RUNBOOK.md](mac/RUNBOOK.md)：独立 Mac 客户端、Mac 网关、检查与双架构打包。

Git 根目录为当前目录。两版本不互相引用源码或运行数据。Windows 启动入口为 `win/启动Aurora.cmd`，Mac 应用包为 `mac/artifacts/Aurora-mac-arm64.zip` 或 `Aurora-mac-x64.zip`。

## 更新发布仓库

用户指定更新完成并通过对应平台验收后，发布到 [NuxusAurora/Aurora_release](https://github.com/NuxusAurora/Aurora_release)，Git 地址为 `https://github.com/NuxusAurora/Aurora_release.git`。本工作区源码远端 `origin` 仍为 `https://github.com/NuxusAurora/Aurora_agent.git`。

| 发布分支 | 平台 | 版本标签 | 更新产物 |
| --- | --- | --- | --- |
| `main` | Windows | `v<主版本>.<次版本>.<修订>` | `Aurora-win-x64.exe` |
| `mac` | Mac | `mac-v<主版本>.<次版本>.<修订>` | `Aurora-mac-arm64.zip` / `Aurora-mac-x64.zip` |

1. 按平台运行各自 RUNBOOK 的构建与验收，确认版本号、实际产物及 SHA-256；现有本地产物仍保留在各平台的 `artifacts/`。
2. 在更新仓库创建对应平台标签和 GitHub Release，标签指向该平台分支，上传匹配的更新产物、版本说明和 SHA-256 校验信息。源码提交继续推送源码仓库。
3. Windows 正式 Release 可标记为 Latest；Mac Release 使用 `make_latest="false"`。GitHub Releases 属于整个仓库，分支不会自动隔离「最新版本」；Mac 更新检查按 `mac-v` 标签和架构选择版本，Windows 检查核对 Windows 版本与产物。API参数依据[GitHub官方发布文档](https://docs.github.com/en/rest/releases/releases#create-a-release)。
4. 发布后读回标签、分支、版本、下载链接、大小和摘要，验证对应客户端可获取正确更新。推送或上传失败保留本地产物并报告，不自动重试。

2026-10-13 已初始化更新仓库的发布说明及 `main`、`mac` 分支，初始提交为 `28641187002832701f533fb3f74dc4c94aac6ab1`；本次未上传客户端更新包。正在开发的 `win/src/ClearDesk.Desktop/ClientUpdates.cs` 仍引用 `NuxusAurora/Aurora_agent`，该任务接续时应改为 `NuxusAurora/Aurora_release` 并验证上述平台约定；本次文档任务未修改该候选源码。
