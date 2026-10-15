# Windows 服务器发布与旧版更新验收

新版本构建、验证后直接发布到 `111.229.103.70`，本机保持旧版本。发布完成与本机更新验收分别记录；用户手动通过「更多功能→更新」安装新版。

## 发布范围

| 位置 | 操作 |
| --- | --- |
| `artifacts/client-updates/<版本>-<唯一标识>/` | 保存候选、上传文件、验证证据及源码提交号 |
| 服务器 `/opt/aurora-updates/windows/<版本>/` | 新增完整自包含单文件，已发布版本不覆盖 |
| 服务器 `/opt/aurora-updates/windows/latest.json` | 验证版本包后原子发布新清单 |
| 本机 `artifacts/app/`、`artifacts/exe/`、其他现用程序路径 | 保留原文件、版本和运行进程 |
| 本机 `%LOCALAPPDATA%/ClearDesk` | 保留账号、对话、记忆、组件和偏好 |

不运行 `scripts/deploy-client.ps1`，不把候选复制到现用目录，不终止或重启现用 Aurora，也不代点更新。Mac、网关业务二进制及原80/443入口保持。需要配套网关时，按[网关手册](gateway-runbook.md)单独验证并记录兼容性，不能把客户端包上传当成网关功能已部署。

## 1. 记录旧版与发布基线

1. 按根 `workbook.md` 登记任务、候选目录、构建缓存及服务器上传目录；检查现有任务与发布占用情况。
2. 记录现用 Aurora 的实际可执行路径、产品版本、SHA-256和PID；同时记录现有 `artifacts/app/Aurora.exe`、`artifacts/exe/Aurora.exe` 的版本与摘要。按实际存在的文件记录，不为补齐基线重建或启动程序。
3. 通过现有SSH隧道读取 `http://127.0.0.1:5284/updates/windows/latest.json`，保存当前清单。新版本必须高于服务器已发布版本和待测本机版本；已发布版本号不能重复使用。
4. 在 `src/ClearDesk.Desktop/ClearDesk.Desktop.csproj` 递增 `<Version>`，完成本次功能的检查、交接和源码提交，按项目队列并入main并在合并后验证。发布从该已完成提交的干净源码快照构建，不夹带其他任务未完成改动；记录提交号。源码推送失败即停止，不自动重试。

例：本机与服务器为1.0.2时，下一个候选可使用1.0.3。版本号变更属于下一次实际发布，本流程文档不修改当前版本。

## 2. 独立构建与候选验收

以下命令从发布源码快照的仓库根目录执行，版本从csproj读取；所有后续PowerShell片段在同一会话执行。`$releaseRoot` 是候选产物目录，不能设置为现用程序目录。

```powershell
$ErrorActionPreference = 'Stop'
[xml]$project = Get-Content -LiteralPath 'win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj' -Raw
$releaseVersion = [string]$project.Project.PropertyGroup.Version
if ($releaseVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version.' }
$releaseId = $releaseVersion.Replace('.', '-') + '-' + [Guid]::NewGuid().ToString('N')
$releaseRoot = [IO.Path]::GetFullPath((Join-Path 'win/artifacts/client-updates' $releaseId))
$releaseCache = Join-Path $env:LOCALAPPDATA 'AuroraBuildCache/windows-release'
rtk proxy powershell -NoProfile -File win/scripts/publish.ps1 -OutputDirectory "$releaseRoot/exe" -ArtifactsPath "$releaseCache"
if ($LASTEXITCODE -ne 0) { throw 'Candidate build failed.' }
```

必须传 `-OutputDirectory`；脚本省略该参数时会写入现用 `artifacts/exe/`。不使用现用 `artifacts/app/` 作为dotnet输出，也不通过 `启动Aurora.cmd` 做候选验收，以免缺失程序时自动重建现用包。

按本次变更执行必要功能检查，再使用[更多功能验证](more-functions-verification.md#复验)中的候选菜单、HTTP契约、安装助手和受影响回归；需要 `download-fixture.exe` 时只复制到独立测试目录。候选程序只用隔离数据的专项验收入口，不以普通模式接入现用账号、对话或桌面。检查失败不上传。证据保存到候选 `evidence/`，构建成功不能替代实际更新或视觉验收。

2026-10-15起，候选必须通过 `deliver-candidate.ps1 -Action Validate` 记录与文件摘要绑定的验证结果，再用 `-Action Stage` 复制同一候选。具体命令和阶段计时见[构建缓存与候选复用](update-pipeline-verification.md)。基础验证脚本为 `validate-client-candidate.ps1`；有本次功能专项检查时，用接受同样参数的验证脚本依次运行基础检查和专项检查，失败必须抛异常或返回非零。不得仅写入批准JSON替代验证。

## 3. 准备服务器包

上传目录包含以下六个文件（含发布后清理依赖`prune-releases.py`），脚本与配置使用同一已验证提交的源码。`package.sha256`覆盖其余五个文件。2026-10-14起客户端1.0.5默认公网HTTPS入口，5284用于旧版兼容与维护；公网配置与验收见[公网连接验证](public-https-verification.md)。

```powershell
function Get-ReleaseSha256([string]$path) {
    $stream = [IO.File]::OpenRead($path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose(); $stream.Dispose() }
}
$uploadRoot = Join-Path $releaseRoot 'upload'
New-Item -ItemType Directory -Path $uploadRoot -ErrorAction Stop | Out-Null
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Stage -CandidateDirectory "$releaseRoot/exe" -DestinationDirectory "$releaseRoot/delivery"
if ($LASTEXITCODE -ne 0) { throw 'Candidate was not validated; stop delivery.' }
Copy-Item -LiteralPath "$releaseRoot/delivery/Aurora.exe" -Destination "$uploadRoot/Aurora-win-x64.exe"
Copy-Item -LiteralPath 'win/scripts/server/deploy-client-updates.sh', 'win/scripts/server/aurora-updates.conf', 'win/scripts/server/prune-releases.py' -Destination $uploadRoot
$asset = Get-Item -LiteralPath "$uploadRoot/Aurora-win-x64.exe"
$releaseManifest = @{
    tag_name = "v$releaseVersion"; draft = $false; prerelease = $false
    assets = @(@{
        name = 'Aurora-win-x64.exe'; size = $asset.Length
        digest = 'sha256:' + (Get-ReleaseSha256 $asset.FullName)
        download_path = "updates/windows/$releaseVersion/Aurora-win-x64.exe"
    })
}
$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText("$uploadRoot/latest.json", ($releaseManifest | ConvertTo-Json -Depth 6), $utf8)
$checksums = foreach ($name in @('Aurora-win-x64.exe', 'latest.json', 'deploy-client-updates.sh', 'aurora-updates.conf', 'prune-releases.py')) {
    (Get-ReleaseSha256 (Join-Path $uploadRoot $name)) + '  ' + $name
}
[IO.File]::WriteAllText("$uploadRoot/package.sha256", (($checksums -join "`n") + "`n"), $utf8)
```

发布清单必须使用实际文件大小与摘要。下载路径仅允许 `updates/windows/<主.次.修订>/Aurora-win-x64.exe`；包内产品版本须与清单一致，不能将松散apphost或只替换的DLL当更新包。脚本需保持LF换行。

## 4. 上传并发布到服务器

沿用现有SSH私钥、用户名、端口及known_hosts；以下为项目当前配置。上传目录每次唯一，仅部署自己的目录。同一服务器客户端发布串行执行，先确认没有其他发布正在进行；异常时保留目录和回执，不自动重复部署。

```powershell
$releaseKey = Join-Path $env:USERPROFILE '.ssh/nuxusaurora.pem'
$releaseRemote = 'ubuntu@111.229.103.70'
$remoteUpload = '/home/ubuntu/aurora-client-update-' + $releaseId
rtk proxy ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=10 -i "$releaseKey" -p 22 $releaseRemote "mkdir -- $remoteUpload"
if ($LASTEXITCODE -ne 0) { throw 'Remote upload directory creation failed.' }
rtk proxy scp -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=10 -i "$releaseKey" -P 22 "$uploadRoot/Aurora-win-x64.exe" "$uploadRoot/latest.json" "$uploadRoot/package.sha256" "$uploadRoot/deploy-client-updates.sh" "$uploadRoot/aurora-updates.conf" "$uploadRoot/prune-releases.py" "${releaseRemote}:$remoteUpload/"
if ($LASTEXITCODE -ne 0) { throw 'Upload failed; stop without retrying.' }
rtk proxy ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=10 -i "$releaseKey" -p 22 $releaseRemote "sudo -n /usr/local/sbin/aurora-deploy-windows $remoteUpload"
if ($LASTEXITCODE -eq 2) { throw 'Server publication succeeded but cleanup failed; inspect cleanup receipt, do not redeploy.' }
if ($LASTEXITCODE -ne 0) { throw 'Server publication failed; preserve the receipt and inspect rollback.' }
```

部署使用 `scripts/server/deploy-client-updates.sh`：检查上传摘要、拒绝覆盖既有版本、安装并验包，再原子替换 `latest.json`，读回健康与清单。现有更新入口已配置时不需重启网关；若缺失自身端口drop-in，应先调查服务器状态，不能当作常规发布继续。失败回退细节和首次端口配置见[更多功能验证](more-functions-verification.md#自有服务器部署)。

## 5. 推送完成与本机保持

用户于2026-10-14明确要求：后续更新推送完成即可，不需要回传确认。

1. 上传后执行步骤4的部署命令，以成功回执作为本次更新推送完成依据；部署脚本内的摘要、安装包、健康与清单检查继续执行。仅上传文件成功不等于发布完成。
2. 保存部署输出中的版本、源码提交号、下载入口和受保护备份路径。成功后无需代理额外回读服务器清单、下载完整包复验，或请求用户回传确认。
3. 本机现用程序和进程保持原样；不替换、安装或重启现用客户端。真实安装仍由用户手动触发，未执行时保留「真实安装待验收」。
4. 上传或部署失败保留产物和回执并报告，不自动重试；退出码2按步骤4记录「发布成功、清理未完成」，不重新部署。

推送完成后保存持久回执并清理本任务临时缓存/源码worktree；持久构建缓存保留供下次增量构建，不属于每次任务清理范围。现用旧版、候选发布包和必要证据保留。服务器失败或仍依赖worktree时按项目规则保留并记录恢复条件。

## 6. 用户手动验收更新

保持步骤5的旧版用于以下测试。代理只记录结果；用户另行明确要求代操作时才执行真实安装。

1. 旧版正常启动或登录不触发更新；只在「更多功能→更新」检查到服务器新版。
2. 下载或关闭更新窗口的取消测试后，旧程序仍可用、现用文件摘要不变。
3. 用户点「安装并重启」后，记录实际下载校验、正常关闭、原路径替换和新版启动；核对原路径产品版本与服务器包摘要，并检查 `%LOCALAPPDATA%/AuroraUpdates/last-update.json`。安装备份位于同目录 `Aurora.previous-<uuid>.exe`。
4. 实际核对账号、聊天、记忆、组件与偏好仍可用；数据目录会有正常运行写入，不能要求全部数据文件字节不变。
5. 新版再次点击更新显示「已是最新」。将安装验收结果补入交接文档；未点击安装时明确保留「真实安装待验收」。

安装助手等旧进程退出后才替换原路径 `Aurora.exe`，新版五秒内退出会尝试回退；安装故障检查回执并保留备份，不绕过助手强行覆盖现用文件。若下一轮仍需旧版回归，从保留的旧包建立独立测试目录并使用隔离数据，不把日常运行版本自动降级。服务器已发布文件也不覆写；修复使用更高版本。

## 发布验收后清理旧构建

用户已授权后续每次服务器发布验收通过后清理旧构建（2026-10-14）。两个部署脚本在现有服务器验收全部通过且解除回滚 trap 后调用同包的 `prune-releases.py`；失败发布不清理。清理失败退出码为2，表示发布成功但清理未完成，不应重新部署同一版本。

- 两个部署入口自行取得 `/var/lock/aurora-release.lock` 并持有至清理结束；调用方不要再用独立 flock 包裹脚本。重新读取 current、运行进程实际路径、latest.json 和最新网关备份的 previous-release.txt，确认没有发布、测试或下载正在使用候选删除项。
- 网关只保留当前版本及最新成功发布对应的上一版；更早 releases 删除。Windows 更新目录保留新清单版本及发布前清单对应的上一版；旧版客户端仍可通过同一清单下载最新版。
- 只清理已完成发布、验收且没有任务依赖的 Aurora 上传目录、上传压缩包和测试构建。明确列出绝对路径并验证真实路径在预期父目录内，不按时间或通配符盲删；其他业务目录不属于清理范围。
- `/var/backups/aurora-gateway` 和 `/var/backups/aurora-updates` 的受保护数据、配置与清单备份保留。旧备份引用的版本目录可能已按保留策略删除，使用前检查；可立即回退的网关为最新备份记录且仍保留的上一版，不用旧账本覆盖新增用量。
- 删除前后核对服务 PID/current、health、最新包摘要与受保护配置/数据摘要；保存删除清单、保留版本、释放大小及验证结果。数据有正常并发写入时先调查差异，不宣称摘要保持。

本次执行记录见 [服务器构建清理](server-build-cleanup.md)。本机现用客户端与本地候选包仍按原规则保留。

## 本流程的验证状态

2026-10-13仅固化流程与默认规则：引用路径、清单字段及上传目录约束已核对，3个PowerShell示例通过语法解析。未执行示例，未递增版本、构建、上传、安装或重启现用客户端。实际更新器及服务器脚本的既有验证见[更多功能验证](more-functions-verification.md)；本流程中的构建/上传示例需在下一次实际发布按上述阶段执行并记录结果。

网关上传包同样必须携带 `prune-releases.py` 并纳入 `package.sha256`。自动清理仅覆盖正式版本目录；上传副本在部署成功、确认无任务依赖后清理，无需额外读回验收。清理回执为本次受保护备份目录内的 `cleanup.json`。专项复验：在Linux执行 `python3 win/tests/ReleaseRetentionChecks.py`，两个shell入口另执行 `bash -n`。

## 服务器固定发布入口

2026-10-14已同步工具版本 `e06dea5` 至 `/opt/aurora-deploy/e06dea5`，`/opt/aurora-deploy/current` 指向该目录，`SHA256SUMS`记录三个源码文件摘要。后续Windows发布使用 `/usr/local/sbin/aurora-deploy-windows <本次上传绝对目录>`，网关使用 `/usr/local/sbin/aurora-deploy-gateway <本次上传绝对目录>`；不再执行旧版本包内的部署脚本，也不额外包裹flock。

固定入口执行同步后的新版部署脚本；本次上传仍须携带同一提交的清理模块并纳入包校验，网关清理调用安装后版本目录中的模块，客户端调用已校验上传目录中的模块。缺少模块或摘要校验失败会在业务发布前停止。发布验收成功后自动保留当前及上一版并清理更早构建，回执位于受保护备份目录的cleanup.json；退出码2只表示清理失败。
