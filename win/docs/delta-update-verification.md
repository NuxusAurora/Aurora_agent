# Windows差分更新

## 行为与兼容

2.0.1客户端支持可选deltas清单。匹配当前运行EXE的大小及SHA-256后，只下载对应`.aud`；在独立暂存目录重建完整EXE，继续执行既有完整摘要、PE x64、单文件标记、Aurora产品和版本校验，安装助手仍只接收完整EXE。

基线不存在/不匹配、补丁404/重定向/网络失败、大小/摘要错误、解码或重建校验失败，都自动回退一次完整包。差分阶段有独立2分钟限时，超时回退；用户主动取消或关闭窗口不启动完整下载，也不安装。完整下载也失败则保留旧程序并清理暂存。更新仍只由用户点击触发，不在登录时检查或安装。

旧客户端忽略deltas，首次升级2.0.1仍下载完整包。安装支持差分的客户端后，后续发布提供匹配基线的补丁即可只下载差异；没有对应基线或补丁不够小时仍完整更新。匹配按文件内容摘要，不依赖仅相同的版本号。

## 模块和格式

- `src/Aurora.Updates/BinaryDelta.cs`：无UI/HTTP/安装依赖的v1格式。64KiB旧块索引、滚动弱校验加逐字节匹配，copy/literal指令经Brotli压缩。固定头含前后大小和SHA-256；解码流式读写，最大512MiB、最多一百万条指令，拒绝越界、截断、尾随解压数据和错误输出，失败只删除本模块创建的重建文件。
- `src/ClearDesk.Desktop/ClientUpdates.cs`：负责可选清单预检、精确基线匹配、无凭据同源HTTP及回退/取消。差分元数据无效时不影响有效完整包，最多8个补丁；路径严格固定在目标版本目录下的`delta-<旧文件小写SHA256>.aud`。
- `tools/Aurora.UpdatePack`和`scripts/package-client-update.ps1`：只消费已验证候选，不重新构建客户端。自动以当前正式安装EXE为默认基线，也可明确提供最多8个旧EXE；必须在本机替换前打包。差分生成后重建复核，只保留小于完整包90%的补丁；完整EXE始终随包发布。
- `scripts/server/validate-client-package.py`、部署脚本及更新Nginx片段：预检全部载荷、清单、差分头和摘要后安装，原子切换清单，内部验证公网差分Range入口；原有完整包路径、网关业务、账号和公网监听保持。固定工具升级使用`install-update-tools.sh`，网关部署脚本与共享清理模块字节不变。

格式是明确的可替换边界；客户端和打包器只共享文件格式库。外部依赖通过HttpClient、源EXE提供器和差分超时参数进入验收，不引入全局状态或业务反向引用。后置解耦复查通过上述直接调用链；原安装助手和恢复内核不修改。

## 复验入口

从仓库根运行：

```powershell
rtk proxy dotnet run --project win/tests/Aurora.UpdateChecks/Aurora.UpdateChecks.csproj -c Release --artifacts-path <独立构建目录> -- <独立结果目录> <真实完整Aurora.exe>
rtk proxy python win/tests/DeltaPackageChecks.py <独立结果目录>
rtk proxy python win/tests/ReleaseRetentionChecks.py
rtk proxy powershell -NoProfile -File win/tests/ClientUpdateInstallerChecks.ps1 -OutputDirectory <独立结果目录>
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <候选目录> -ValidationScript win/scripts/validate-update-candidate.ps1
```

Python与保留测试在Linux执行；Windows无可用python时可使用Codex依赖运行时的Python，保留测试的`/proc/maps`断言不适用于Windows。所有运行/构建输出登记到任务独立目录，服务器流程见[服务器发布](server-release-workflow.md)。

`validate-update-candidate.ps1`依次运行原生工具/连接/消息基础验收、真实EXE差分/回退契约及更多功能更新入口验收；更多功能探针即使退出0，也要求不存在error.txt并有完整checks.json。候选通过后才Stage、打包、发布和本机安装，复用同一EXE。

## 已观察结果

预提交功能候选完整包216782511字节，基于已安装114d3ff生成664914字节差分（约0.31%），重建SHA-256一致；这是本次实际代码改动样本，不承诺所有改动比例。单字节真实EXE夹具差分12815字节，客户端无需完整请求即可重建。

预提交58项差分/回退检查、51项更多功能/更新UI检查、23项安装助手回归通过；Linux13项发布包预检和6项版本保留测试通过。增加了超时必须实际到达HTTP的断言，最终main候选上再次运行包含该断言的更新专项验证。最终候选、补丁、SHA-256、源码提交、服务器发布和本机安装回执集中保存到`artifacts/delta-update`；未产生成功回执的操作不计完成。

2026-10-15交付完成：main客户端候选`9e8f4fde6e49a749f5c9828cda13e9b33edf4dbe`通过59项差分/回退检查、51项更新入口检查及原生工具/连接/消息专项；发布包预检16项、Linux版本保留6项、安装助手23项通过。最终EXE为216782511字节，SHA-256为`4bd4b78bf37cf6a2e9e5942a18d03b9787b00565a73fbe0db559940f9cdb722f`；基于本机114d3ff载荷的差分664287字节（0.31%），重建摘要一致。服务器工具固定到9e8f4fd；更新静态配置后续修正大括号正则的引号（bfb4e4e），客户端不重建。

首次发布因Nginx正则缺引号而失败，自动恢复旧配置/清单；失败的未公开2.0.1载荷核对摘要后移入该次受保护备份，不覆盖已发布版本。修正片段经服务器隔离`nginx -t`和实际部署验证后成功发布2.0.1，公网清单、完整包HEAD及差分Range头一致；网关业务、其他Nginx配置与数据摘要保持，自动保留2.0.0/2.0.1。备份目录为`/var/backups/aurora-updates/aurora-client-update-2-0-1-dcee4679063048b28be34d16e4e25902-nginxfix`。

同一候选已从正式路径安装启动，版本`2.0.1+9e8f4fd…`，进程响应及可见窗口通过独立复核；完整程序/数据备份和受限ACL通过，启动前数据摘要不变，安装约49.65秒。回执见`artifacts/delta-update/evidence/{server-tools.txt,server-release.txt,local-install.json,installed-verification.json}`；完整候选、交付及差分包仍保留。尚无从旧客户端界面实际点击升级到下一版的生产验收；本次差分下载/重建/回退由真实EXE和HTTP契约覆盖，正式本机交付使用已验证完整候选。
