# Windows Light 单一客户端（2.0.26）

用户2026-10-19要求删除Pro功能及相关构建、代码。Windows仅提供Light：移除模式切换/首次说明、大窗口/项目侧栏/独立项目会话、Office/PDF工作执行模块、思考拉杆/声音/贴图以及专用测试和脚本。删除`Aurora.Work`及OpenXML、ClosedXML、PdfPig的客户端依赖链。

Light继续使用`ClearDesk/light/`下的历史、草稿、规划记录和记忆；应用根账号、设置、恢复数据及旧`pro/`用户文件保留。旧`agent-variant.txt`不读取、不迁移。Mac源码及共享网关对旧客户端的协议兼容不在本次删除范围。

## 源码与入口

- `MainWindow.LightLayout.cs`、`MainWindow.Account.cs`和`MainWindow.Draft.cs`分别拥有Light布局、头像菜单和草稿；不再通过Pro项目会话绑定。
- `GatewayPlanner`仅发送`light`请求；`NativeToolRuntime`不再创建或执行Office工作运行时。Light文件、终端、网络、图片、浏览器与桌面能力继续经过原审批/路径/取消契约。
- 本机API不再注册项目、Pro会话、切换模式或模式说明操作，schema只公布`light`，HTTP和执行边界均拒绝旧目标。Python客户端同步收敛。
- `MainWindow.Thinking.cs`保留Light原有固定转速/呼吸/同向停止；删除档位偏好、机械拉杆和反馈依赖。
- 初始`ChatSurface.Height`由32改为40，与52高紧凑视口扣除12边距一致，避免首次展开时输入行跳8个DIP。输入探针按实际经过时间检查240ms停止过渡，不假定繁忙Dispatcher必能观察第一帧。

## 复验

使用独立任务输出，不覆盖正式或服务器产物：

```powershell
rtk dotnet run --project win/tests/Aurora.AgentLoopChecks -c Release --artifacts-path <独立缓存>/checks-build -- <独立缓存>/checks
rtk dotnet run --project win/tests/Aurora.ToolChecks -c Release --artifacts-path <独立缓存>/tools-build -- <独立缓存>/tools
rtk dotnet run --project win/tests/Aurora.ControlApiChecks -c Release --artifacts-path <独立缓存>/api-build -- <独立缓存>/api
rtk proxy powershell -NoProfile -File win/scripts/publish.ps1 -OutputDirectory <独立候选> -ArtifactsPath <独立缓存>/release-build
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <独立候选> -ValidationScript win/scripts/validate-light-only-candidate.ps1
```

`--light-only-smoke <独立目录>`检查旧Pro偏好/数据保留、Light历史/草稿/布局、程序集类型与依赖、API目录/目标拒绝及Light网关请求。候选脚本另覆盖原生工具、连接、消息/输入、API、快捷更新、任务统计、菜单、打字、启动、审批和额度。

最终源码载荷为`334c3cf81aa18b605605867024efff5dce55bc71`，编译零错误/警告；任务循环160项、原生工具251项、API合同29项及HTTP大文件15项通过。main上的最终单文件13组验收全部通过，包含消息/输入、Light专项16项、连接54项、审批27项、API组合25项、快捷更新16项、结果链接43项、更新菜单34项、任务统计7项、打字、启动和额度23项。模拟供应商回路与真实本机工具/窗口检查分别执行，未声称真实供应商任务验收。

2026-10-19已通过统一安装脚本更新正式目录`C:/Users/jacky/AppData/Local/Programs/Aurora`并启动，版本`2.0.26+334c3cf81aa18b605605867024efff5dce55bc71`。进程28260的窗口可见且响应正常；程序替换前后用户数据摘要一致。安装保留最近两份完整可恢复备份，受限ACL新备份为`client-install-6b6fe71079de43389a6163114884a2a3`；旧Pro用户数据保留。未发布服务器。

正式单文件228989868字节，相比上一安装248989231字节减少19999363字节（约20MB、8.03%）。SHA-256为`53FD446A364AB91E3EAE746D0D243DB253170B9300EDE0DCED44119590DFC032`，构建输入摘要为`0c3942c71e4689b294d6d3c7e02d64ea74e2198a5e41dbd6a3c96396370f148a`。

按用户空间规则，候选/交付副本、构建中间件和原始验证文件已删除：本任务缓存35个顶层目标、4296个文件、1290453344逻辑字节；已移除模块的`win/src/Aurora.Work`、`win/tests/Aurora.ModeChecks`残留构建另删除17997637逻辑字节。正式安装和规定保留的两份恢复备份继续使用。原始截图/回执已不可供读取，复查须按上述源码和配方重建；仅保留本文文字摘要，队列会话文件在释放锁后移除。

2026-10-19按用户追加要求，先通过远端`main`确认`fa9a50f`及其祖先移除提交已推送，再清理Pro旧源码副本和构建残留。删除`win/artifacts/`下的`pro-work`、`project-conversations`、`light-pro-isolation`、`mode-introduction`和四个`throttle-*-20261018`目录，删除任务缓存`chat-polish-01a13aed`、`aurora-pro-dock-startup-20261014`，以及Desktop/Tools和对应两个测试项目的旧`bin/obj`；在各自构建锁内清空`AuroraBuildCache`中的两个仓库标识缓存和`windows-release`旧Windows载荷。共21个目标、5439个文件、1072032061逻辑字节（约1.07GB）；三个共享缓存入口只留零字节锁文件。清理前后C/D卷合计空闲增加1085931520字节，受文件系统分配及并发写入影响，与逻辑字节分别记录。

上述目录已复查删除或清空，`win/src`、`win/tests`中旧`Aurora.Work`程序集和项目侧栏生成代码为零。正式2.0.26进程28260仍从安装目录运行、窗口`Aurora-light`响应正常；Light源码、真实用户数据、两份受保护安装恢复备份及Git历史保留。本次仅清理可再生旧产物，未重新构建或重复产品验收；新增扫描清单未落盘，已删除的旧源码快照和原始证据须从Git及测试配方重新生成。

## 解耦约定与复查

通过，检查范围为App组合、Planner、Tools、ControlApi、WPF及直接调用链。Light账号菜单与草稿分别独立绑定，消息和取消不再路由项目会话；思考帧订阅、窗口回调和API工具上下文仍由原生命周期清理。最终diff、调用方、程序集依赖及13组真实单文件检查共同确认删除Pro不影响Light，没有新增反向/循环依赖或跨模块可变状态。共享Protocol保留旧客户端/Mac的线协议和工具schema，不持有Office执行器或引用Office库；这部分兼容合同为明确保留项。

## Light服务器发布（2.0.27，2026-10-19）

用户要求将当前Light客户端发布至既定服务器。发布前服务器为2.0.25、本机为2.0.26，按版本递增规则将客户端版本改为2.0.27；更新器、安装定义与网关业务不变。任务独立worktree的首轮完整单文件构建及13组Light候选检查通过（137.77秒）；提交后复验发现下述登录窗口置顶问题，在任务worktree修复并重新验收后才进入main队列。最终发布包从已提交干净源码构建并重新绑定候选验收。发布期间保留正式本机2.0.26、PID28260及原app/exe基线。

登录窗口原有WPF Owner正确，但主窗口变为置顶后，原生Z序检查确认登录窗口仍位于其后（子窗口Topmost=false）；原断言连续复现失败。`MainWindow.GatewayConnection.cs`为从属窗口单向绑定主窗口Topmost，关闭时清除绑定，复用原生窗口生命周期；修复后54项连接检查通过，子窗口原生Z序位于主窗口之前，置顶/取消置顶、复用/重新打开及关闭清理保持。已目检实际登录窗口预览，保持现有WPF品牌、内容和布局。临时诊断代码已撤回，不进入发布源码。

复验还曾出现一次固定160帧内未完成两圈的动效采样失败（7457.53毫秒、458.76度）；当时Windows快速设置占据前台，已收起后重新验证，未修改动效实现或降低断言。后续以完整候选成功回执记录最终状态，不将失败尝试计为通过。

置顶修复后的单文件13组完整验收全部通过（118.44秒），消息动效原断言保持。另通过更新/差分21项、安装助手23项和服务器包预检16项，共60项更新链路检查。

发布边界复查通过：版本仅由现有工程元数据拥有，登录从属窗口绑定只连接现有WPF窗口属性并在关闭时解除，不接触账号持久化、网络或领域状态；打包/部署继续消费同一验证单文件和摘要。在线EXE与官网Setup使用原有独立入口，旧客户端兼容和用户主动安装边界保持。

实际源码载荷`583431de80f6527a3f6814e135eee0e08c71eb8c`已排队并入main `629a21a`并推送；合并后逐项比对客户端、安装器和发布脚本输入一致，保留并发网站改动。干净源码的最终单文件13组验收全部通过（101.13秒），输入摘要`df75abc9279ccc71c8e071f92c2fc793222620f8498ad7545fc47f375d15ddeb`。完整EXE为228989868字节，SHA-256 `EB5ED3D81E79C715E533601AC3996F5CB7CD867262C79680D2F67674EA135E7C`。分别对服务器2.0.25及本机2.0.26实际摘要生成758968/727600字节差分，两者重建后均与完整EXE一致。

官网Setup为`Aurora-Setup-2.0.27-win-x64.exe`，292400134字节，SHA-256 `2F8D2940893E86B77E237AD792431CFDF77CEC0A5B213D1BC87997349ADF02F6`。沿用未修改的Inno安装定义、6.7.3编译器和Microsoft有效签名的WebView2 x64离线安装器，封装工具签名亦有效。独立测试身份40项安装/升级/重装/卸载及六类模拟数据保留检查通过；内嵌菜单验证使用现有`--update-smoke`语义入口，不据此声称物理鼠标验收。

已发布至111.229.103.70：固定入口仅执行一次，更新清单为2.0.27；受保护回执位于`/var/backups/aurora-updates/aurora-client-update-2-0-27-light-20261019`。本地PowerShell回执捕获将Nginx正常stderr误判为错误，外层命令退出1；随后仅只读诊断，确认服务端`published.json`/`public-published.json`、健康检查及`cleanup.json`的`status=verified`均已形成，发布锁已释放，没有重复部署或覆写同版本。服务器保留2.0.25/2.0.27并删除2.0.23。

官网Setup另在既有发布锁内按摘要原子安装成功（部署命令退出0），受保护回执为`/var/backups/aurora-updates/installer-1093871e9f97433f980f00b264f013d4/receipt.json`。原动态下载映射、门户源码摘要和PID776366保持，ready=200、匿名下载401。更新元数据入口为`https://nuxusaurora.cn/updates/windows/latest.json`，官网安装器入口为`https://nuxusaurora.cn/downloads/aurora/windows`；未额外下载生产完整包，未代点产品更新。

本机三个程序基线摘要保持，正式客户端仍为2.0.26、PID28260且响应正常；真实用户主动下载/安装2.0.27尚未执行。临时测试安装和编译器已正常卸载；两个服务器上传目录确认无进程引用后删除，共13个文件、522900298逻辑字节，正式发布载荷与门户PID保持。任务独立源码worktree及本地分支已回收，候选、Setup、构建、下载工具、原始截图/诊断及六个已核对标记的模拟数据文件清理3474个文件、2812768671逻辑字节；C卷观察到空闲增加2818297856字节，分配与并发差异不计为逻辑文件大小。真实用户数据、规定安装恢复备份及服务器受保护发布回执保留；本机原始证据与载荷副本已不可用，后续须按源码和配方重新生成。
