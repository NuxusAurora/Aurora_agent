# Windows 构建缓存与候选复用

## 入口与边界

`scripts/publish.ps1` 保持原有 Release / win-x64 / 自包含单文件参数。默认缓存位于 `%LOCALAPPDATA%/AuroraBuildCache/<Git公共目录摘要>/release-win-x64-single`，同一仓库的worktree共用缓存；独立源码快照发布显式使用 `%LOCALAPPDATA%/AuroraBuildCache/windows-release`。缓存与候选均使用独占文件句柄锁，等待最多10分钟，进程退出自动释放，锁文件存在不代表占用。显式 `-ArtifactsPath` 仍受锁保护，脚本不再自动删除缓存。

缓存属于可再生工具数据，不作为交付物或成功证据。候选目录保持任务独立。禁止在持有锁的构建过程中清理缓存；磁盘清理时先核对绝对路径、占用和依赖。Git工作区、源码和NuGet下载缓存不由此锁隔离。串行缓存不应被未采用此脚本的dotnet命令共用。

源码、资源、工程、Directory.Build/Packages、NuGet配置、源码提交、SDK版本及打包脚本内容组成输入摘要。`candidate.json`记录输入摘要、实际源码提交、EXE大小和SHA-256；输入及EXE摘要均一致才跳过publish。未提交源码会计入输入摘要，正式发布仍必须从已完成提交的干净快照运行。编译过程中输入变化会保留产物但不生成可交付回执。自定义环境/MSBuild导入或包源内容变化不在完整环境重现保证内，此类变更应换新缓存/候选并重新验证。

`deliver-candidate.ps1` 只消费候选和验证回执，不调用编译器，不接入账号、恢复或安装逻辑。验证失败删除旧批准；文件变化使批准失效。Stage只写全新目录，校验复制后摘要并输出 `delivery.json`。不把整个候选目录作为安装载荷；程序载荷仍为 `Aurora.exe`，JSON、锁文件与证据留在候选/交付记录中。

## 执行

从仓库根目录运行，路径按任务替换：

```powershell
rtk proxy powershell -NoProfile -File win/scripts/publish.ps1 -OutputDirectory <候选目录>
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <候选目录> -ValidationScript win/scripts/validate-client-candidate.ps1
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Stage -CandidateDirectory <候选目录> -DestinationDirectory <全新交付目录>
```

验证脚本接受 `-Executable` 和 `-EvidenceDirectory`，在独立PowerShell进程运行；失败须抛异常/非零退出，原生命令的退出码须显式检查。基础验证串行执行native-tools/connection/message隔离验收；功能专项验证追加到任务验证脚本中。视觉和实际安装验收仍按受影响范围执行。

服务器上传使用Stage复制的同一EXE并改名 `Aurora-win-x64.exe`，清单按实际摘要生成；本机交付也使用Stage的同一EXE，不再次publish。现有正式安装目录的精确退出、受限ACL完整程序/数据备份、替换、回退及窗口核验仍按项目规则执行，Stage本身不安装。此次为工具脚本修改，无客户端行为变化，不为安装脚本而重装现用客户端。

`publish-timing.json`记录锁等待、构建总阶段（含restore/编译/打包）与总耗时；复用时记录reused=true。`validated.json`记录验证耗时，基础验证还记录三项检查耗时；`delivery.json`记录复制及校验耗时。其他阶段统一包装任务已有PowerShell脚本：

```powershell
rtk proxy powershell -NoProfile -File win/scripts/measure-release-step.ps1 -Stage upload -ReceiptDirectory <计时目录> -Script <上传脚本>
```

在PowerShell内调用可用 `-ScriptArguments @('参数名','参数值')` 传参。上传、服务器部署、本机备份、本机安装分别命名独立阶段；脚本必须检查原生命令退出码。包装器成功/失败均写唯一JSON，只记阶段名、时间和结果，不记参数、凭据或输出。不为测时额外上传、安装或重跑已经成功的阶段。计时不替代原成功回执。

## 验证与交接（2026-10-15）

专项回归：`rtk proxy powershell -NoProfile -File win/tests/PublishPipelineChecks.ps1 -OutputDirectory <独立新目录>`。22项检查通过，覆盖候选复用、源码/SDK/提交变化、篡改拒绝、验证失败撤销旧批准、构建失败、构建中源码变化、独占缓存锁、默认持久缓存、同文件交付、拒绝覆盖、失败阶段计时。

真实已提交源码快照（仅覆盖本次打包脚本）打包成功：冷构建15.13秒/总16.44秒；同一缓存向新目录打包3.30秒/总4.65秒；已有候选直接复用0.74秒。此为本机单次样本，不是所有更新总耗时承诺。上传/正式安装未执行，计时包装器的失败路径及成功/失败候选交付通过隔离夹具验证。

完整应用基础验收真实运行时，native-tools探针返回非零，error.txt为 `Sequence contains no elements / NativeToolsProbe.RunAsync`；验证脚本正确拒绝批准，connection/message未继续执行。不修改应用探针或声称客户端完整回归通过。该应用来自本次脚本变更前的已提交源码快照，不包含其他任务当前未提交变更。失败证据保存在 `artifacts/update-pipeline/evidence`，本次工具回归结果与测时摘要一并保存。后续真实功能交付仍须先解决该探针失败或使用符合本次影响范围且实际通过的专项验证脚本。

解耦复查：通过，限publish → common、deliver → common及独立验证脚本调用链。构建拥有缓存与输入摘要，验证拥有与产物绑定的批准，交付仅复制已验证文件且没有编译调用；锁在finally释放，失败不发布批准，通用计时不含业务动作或反向应用依赖。正式服务器发布/本机安装规则不因计时或缓存改变。

后续修复：2026-10-15用户要求继续排查后，已修正原生探针对开发目录数量的假设，并同步旧消息/输入探针与当前独立窗口、紧凑高度、用户身份和短活动状态契约。零/多个开发根及消息串联输入已复验通过，根因、回归入口和最终候选证据见[原生工具验收](native-tools-verification.md#2026-10-15-独立发布包探针修复)。上文失败保留为本轮构建优化首次验收的历史记录。

## 正式安装与WebView收尾备份（2026-10-15）

`scripts/install-client-candidate.ps1 -DeliveryDirectory <Stage交付目录> -EvidenceDirectory <回执目录>` 复用已批准的EXE，校验输入/输出摘要及大小，不触发构建。仅正常关闭精确匹配 `%LOCALAPPDATA%/Programs/Aurora/Aurora.exe` 的进程；由安装锁串行保护正式程序和数据操作。

此前安装脚本在遍历ClearDesk后立即打开每个文件计算摘要，WebView退出收尾删除临时lockfile会使读取失败。新流程先等候引用本Aurora数据目录的WebView进程自行退出（限时，不终止其他应用），再由 `backup-snapshot.ps1` 连续取得两个一致的完整目录摘要；遇到文件消失、目录消失或共享锁，只在限时内重新枚举整棵目录，不跳过任何文件名。权限或重解析点错误直接停止。

程序和ClearDesk均完整复制到受限ACL的独立备份快照，包含既有程序备份、持久lockfile及空目录。复制前后的源目录摘要必须与备份摘要一致；复制中发生变化时最多重试三次，每次使用新目录并保留未完成快照。持久变化/占用或备份不匹配时不得替换。安装只更新EXE；安装后、启动前再次核对数据摘要，启动后核对版本、文件摘要、进程响应和可见窗口。失败只恢复程序，不覆盖用户数据，现有备份保留。

专项验证：`rtk proxy powershell -NoProfile -File win/tests/BackupSnapshotChecks.ps1 -OutputDirectory <全新隔离目录>`。14项通过，覆盖枚举后锁文件消失、持续锁文件仍被备份、完整目录/空目录摘要、复制期间变化重新生成整份快照、持续变化拒绝、永久共享锁限时失败、权限错误立即失败，以及只等待Aurora自有WebView配置目录。正式安装真实结果保存在指定EvidenceDirectory的 `local-install.json`，失败写唯一的 `install-failed-*.json`；回执不包含文件内容或完整命令参数。

解耦复查：通过，快照模块只拥有目录读取、稳定性判断和备份副本；安装模块负责已验证候选、精确进程退出、ACL、替换/程序回退和启动核验。客户端、WebView组件、账号和封存恢复源码不参与此次修改。已验证的114d3ff客户端可直接安装，无需因安装脚本修复重新编译。

实际交付：安装工具修复`986b3f5`已在main复验14项并推送。复用`artifacts/native-probe/candidate-114d3ff`原EXE安装至`%LOCALAPPDATA%/Programs/Aurora/Aurora.exe`，版本`2.0.0+114d3ff`，SHA-256与原候选一致。完整程序与ClearDesk备份一次通过，备份ACL仅当前用户和SYSTEM可访问；替换前后、启动前的数据摘要一致。正式路径启动8秒后及再次独立检查均Responding=True、具有窗口句柄且安装检查窗口可见；安装包装总耗时44.52秒。回执为`artifacts/native-probe/evidence/local-install.json`及`summary.json`。保留所有旧备份和候选，未重新构建、未发布服务器。

## 安装备份保留策略（2026-10-15）

用户授权清理旧安装副本并仅保留最近两份可恢复备份，取代上文历史记录中的无限保留策略。`install-client-candidate.ps1` 在现有 `.candidate.lock` 独占句柄内调用 `backup-retention.ps1`；程序/数据完整备份、安装与可见窗口验证成功后，生成 `complete.json`（相对快照路径、UTC完成时间及程序/数据完整清单的SHA-256）。先校验最新两份的全部文件，再删除更旧的已完成安装备份。校验失败时不删除；未知/未完成副本保留并由空间门槛阻止持续填满磁盘。

保留工具只管理指定 `AuroraDeploymentBackups` 根目录的直接子目录 `client-install-<32位十六进制>`；删除前核对绝对路径及全树重解析点。`ClearDesk`、其他备份类型、程序安装目录及客户端/账号/封存恢复源码不在删除范围。保留调用方必须持有同一安装锁，不能单独并发调用。完整目录备份最多三次尝试，安装前按程序+数据三份容量加1 GiB余量检查可用空间；不足即停止，不退出正在运行的Aurora。保留策略失败只输出警告和 `backup-retention.json`，不回滚已验证成功的安装。

隔离回归：`rtk proxy powershell -NoProfile -File win/scripts/test-backup-retention.ps1 -TestDirectory <任务隔离目录>`，覆盖保留最近两份、WhatIf不删除、完整性损坏先失败、未知/未完成目录保留、越界和目录链接拒绝、空间不足拒绝。原 `BackupSnapshotChecks.ps1` 14项回归通过。此修改仅作用安装工具，无需重新构建或重装客户端。

解耦复查：通过，安装器拥有成功完成时机、安装锁和警告；保留工具仅消费备份清单与文件系统，复用现有快照/摘要工具；不依赖客户端、账号领域或恢复内核，不写实际用户数据。句柄由安装器finally释放，删除前验证两份存活副本，未知副本不自动推断为完成。

实际清理：删除19个旧client-install目录（包括一个未完成旧副本），保留最近两份22783e2c898a48a690d7730e5a0d4256、747c3d0ebd9b4fef87aa5454e1046d65。两份均有原安装成功/数据保持回执，本次完成全载荷稳定摘要与复核，并导入完成标记；未通过实际回退安装重新运行旧版。清理释放约34.62 GiB，C盘可用约35.77 GiB（系统同时运行，余量会变动）。账号、聊天及其他持久文件清理前后SHA-256清单摘要一致；不含正在占用的.lock、工作区及WebView缓存。未退出/替换现用客户端，未修改账号和聊天。实际删除计划/结果在artifacts/backup-retention-20261015/cleanup-{plan,result}.json；它们是本机证据，不提交备份内容。

## 跨PowerShell备份摘要兼容（2026-10-18）

2.0.11本机安装后的保留检查误报程序备份摘要不符：旧清单使用`Sort-Object -CaseSensitive`，Windows PowerShell 5.1（.NET Framework/NLS）与PowerShell 7（.NET/ICU）的排序不同。只读核对三个现有安装备份发现：每份程序备份均匹配原生成环境保存的摘要，两环境按Ordinal重新排序后的摘要逐份一致，未发现程序文件内容损坏。

`backup-retention.ps1`的新完成标记为`schema=2, manifest_format=ordinal-v1`，清单所有记录按`StringComparer.Ordinal`排序后再算SHA-256，包含文件大小、内容摘要、目录及空目录。旧schema 1标记保持原样：先匹配本环境原排序摘要，不符时用另一原PowerShell环境只对已读取的清单重新排序并计算摘要，仍须精确匹配原标记。助手通过标准输入接收清单，隐藏运行、禁用Profile、有20秒上限，不读取备份路径或修改文件；缺少原环境、摘要仍不符或未知格式时停止清理。快照复制及安装器生命周期不变，不改客户端、ClearDesk或恢复内核。

`tests/BackupRetentionCompatibilityChecks.ps1 -TestDirectory <全新目录>`先在修复前复现跨版本核验失败；修复后双向新/旧格式、保留原标记、程序/数据损坏拒绝、三种区域设置、未知格式拒绝及助手仅返回单个布尔结果共27项通过。原保留策略测试及14项`BackupSnapshotChecks.ps1`分别在5.1和7通过，以上检查已在main实际提交630db64重新执行并通过。解耦复查通过，范围为安装器→完成标记/保留检查→既有完整快照读取；旧格式助手仅处理排序/摘要，没有删除或用户数据入口，删除仍由保留模块在安装锁及原路径边界内执行。

正式清理已在安装锁内完成：全量验证最近两份程序/数据备份后删除较旧的`client-install-3bba4cb3083844178e0851258c974bfc`，保留`306ab22cc05d4732bf28bf61a035b7ea`与`40edfa41007a4135a11fe47c44d18f22`，完整安装备份数为2。原schema 1完成标记未改写，其他备份类型目录保持；随后用Windows PowerShell 5.1再次全量核验通过且没有待删除项，PowerShell 7实际清理亦通过。证据为`artifacts/backup-digest-fix-20261018/cleanup-result.json`、`cross-runtime-audit.json`、`main-compatibility/checks.json`及`verification.json`。自动安装保留入口直接使用本修复，无需重建或重装客户端；本机仍运行2.0.11/PID32488，未操作ClearDesk用户数据或服务器。未实际执行旧版回退安装。
