# 更多功能与客户端更新（2026-10-13）

## 头像右侧快捷更新（2026-10-18）

2.0.11在正常启动后静默检查公开更新元数据，运行期间每30分钟复查一次；不发送账号令牌、不下载程序。发现新版后，Light紧凑输入条、Light展开顶部和Pro顶部的头像右侧显示下载图标，悬停显示目标版本。没有新版则隐藏并收回空间；检查失败保持已知新版且不打断聊天。用户点击一次直接进入现有更新窗口并开始下载，沿用差分/完整包回退、大小/SHA-256/版本/单文件校验、可取消下载与安装助手，成功后安装重启；失败保留重试。活动请求、账号/恢复/设置操作期间禁用快捷入口。

入口：`AccountMenuView.xaml(.cs)`只显示状态并发出点击；`MainWindow.UpdateAvailability.cs`拥有新版快照、20秒查询超时、串行轮询和关窗取消；`MainWindow.MoreFunctions.cs`复用单一更新窗口并同步手动检查结果；`UpdateWindow.PrepareQuickInstall`仅将已经检测的发布快照交给原下载流程。App使用独立无Cookie/无重定向HTTP客户端，退出时释放。Core、Protocol、网关、Mac及封存恢复内核未修改。

专项：`--quick-update-smoke <独立目录>`（目录预置同版本单文件`download-fixture.exe`）；`scripts/validate-update-candidate.ps1`串行执行基础客户端、差分契约、原菜单更新和快捷更新检查。分支候选与main实际提交d7e678c的候选均通过基础客户端、快捷更新17项、原菜单更新51项及差分/回退59项，覆盖延迟/重复查询、三处头像布局、360宽度、查询失败/无新版、忙碌防护、单击下载、失败重试、校验后一次交接和关闭后晚结果丢弃。Light两种状态与Pro截图已目检。

正式交付：`artifacts/avatar-quick-update-20261018/candidate-main-d7e678c`通过验证后原样Stage到`delivery`，由既有`install-client-candidate.ps1`安装；正式路径版本`2.0.11+d7e678c`，PID32488响应且窗口可见，EXE SHA-256为`4ADE6D13D156456A9E778ADDDB5ECAF6E998915579E57FED057F80F95C396453`。程序与ClearDesk完整备份一次成功，替换后/启动前数据摘要一致。候选验证、PNG与安装回执保存在该任务目录，汇总为`verification.json`。

安装时的保留警告：安装成功后自动保留检查返回`Retained program backup digest mismatch.`，脚本按既有规则停止备份清理、保留备份，不回滚已通过验证的客户端；`install/backup-retention.json`保留当时的`needs-attention`回执。用户随后授权修复，现已解决PowerShell清单排序差异，并在安装锁内验证和清理至最近两份完整备份；当前结果见[备份摘要兼容](update-pipeline-verification.md#跨powershell备份摘要兼容2026-10-18)。

解耦复查：通过，范围为App→MainWindow查询/入口→头像视图及UpdateWindow→ClientUpdates/原安装交接。UI不读写下载内部状态或用户数据；网络与安装器仍由既有适配器拥有，后台与下载取消源相互独立，窗口订阅在finally解除，关窗取消查询并拒绝晚结果。保留现有WPF组合层及系统PowerShell安装依赖。设计沿用现有深色界面、34像素桌面按钮、悬停/焦点/禁用状态与辅助名称；未做全平台无障碍验收。

本节为最新行为，取代下文历史记录中“仅打开菜单才检查”的限制；登录仍不自动下载或安装。此次未授权服务器发布。

## 菜单收起与退出文案（2026-10-14）

「关闭」改为「退出Aurora」。展开菜单时，入口按钮通过局部样式绑定菜单IsOpen暂停鼠标命中，让原生菜单捕获的外部点击负责收起；关闭后自动恢复命中。整合复验确认事件顺序为：原生菜单在入口区域按下时先失焦关闭，随后同一手势继续进入按钮的MouseUp与Click，而且ContextMenu的Closed回调可能晚于Click。窗口级输入守卫因此在菜单展开期间的PreviewMouseDown阶段提前识别入口点击，只抑制这一次Click，并在最终MouseUp处理完成后清理。释放发生在应用外时由下一次按下清理，窗口关闭也清理。保留键盘、菜单命令及原退出清理链。

独立Release构建0警告/0错误；`--more-functions-smoke`共46项通过，包括真实鼠标连续三轮展开/再次点击收起、外部点击、Escape、登录及活动请求退出清理。测试将自有Aurora窗口提升至顶层，并在注入点击前核对屏幕坐标命中的窗口属于当前测试进程，避免误点其他应用；下载fixture使用本次构建的同版本单文件。`--work-smoke`另有29项通过。已查看WPF菜单PNG，「退出Aurora」完整显示，沿用既有深色样式与精简文案。证据：`artifacts/menu-toggle-01a13a27/evidence/checks.json`、`mouse-trace.json`及`menu.png`。

解耦复查：范围限入口按钮→ContextMenu及既有关闭调用链，菜单状态仍由WPF拥有；手势状态仅属本窗口，无新领域依赖或持久化，临时输入回调在释放、下一次按下或窗口关闭时解除。按用户要求交接到「规划 Pro 承担 Work 能力」后续合并推送，不替换现用客户端。

## 当前实现

聊天展开后右上角显示「更多功能」，登录/恢复移入原生下拉项，追加更新、重启、退出Aurora。沿用深色面板、系统字体和清楚的焦点/悬停/禁用状态，360宽度仍完整显示两个档位和入口。退出和重启先取消活动请求并走窗口原有清理；重复重启不会启动多个候选进程，启动失败保留原窗口。

用户最新要求release改放自有服务器111.229.103.70，复用SSH隧道。客户端1.0.2只在点击「更多功能→更新」时检查和下载，不在登录或启动时自动更新。地址取已保存的网关服务器地址，未配置时用`http://127.0.0.1:5284/`；更新只读取同来源`updates/windows/latest.json`和受约束的版本路径，不发送Aurora账号或令牌。HTTPS与本机回环HTTP允许，公网HTTP、跨来源/任意路径不允许。不存在发布包、网络错误和已是最新分别显示真实状态。新版本通过「安装并重启」开始下载，可取消；大小/SHA-256/x64/Aurora版本/完整单文件标记均校验后才交接。

安装助手在`%TEMP%/AuroraUpdates/<uuid>/`就绪后，当前应用才正常关闭。助手等待旧进程退出，再仅替换原路径的Aurora.exe，旧程序保留为同目录`Aurora.previous-<uuid>.exe`；不触碰账号、聊天、记忆、组件或网关数据。新程序在五秒内退出时尝试还原备份。结果在`%LOCALAPPDATA%/AuroraUpdates/last-update.json`，临时目录结束后删除；安装后旧松散DLL不删除，更新包必须是完整单文件。

源码入口：`MainWindow.xaml`/`MainWindow.MoreFunctions.cs`；登录与恢复复用原入口；`UpdateWindow.xaml(.cs)`拥有取消源和状态；`ClientUpdates.cs`拥有发布契约、下载、验证及暂存；App组合`ApplicationLifecycle.cs`与内嵌`Assets/ClientUpdateInstaller.ps1`。Core、Protocol、规划器和封存恢复内核未修改。

## 验证与证据

- Release完整包和Windows x64自包含单文件构建通过，无警告。产物为`artifacts/more-functions/app/Aurora.exe`及`exe/Aurora.exe`。
- 完整包34项、main提交4fd02e1上重新构建的单文件33项实际WPF/替换HTTP检查通过：菜单内容/名称/宽度、Escape/二次点击/收起、原登录路由、真实禁用状态、版本选择/拒绝降级、服务器来源替换、错误/重试、检查与下载取消、摘要/大小/产品版本/单文件校验，以及活动请求下关闭/重启/失败保留与去重。完整包另验证松散apphost不能冒充更新包。
- 23项真实安装助手检查通过：就绪握手、旧进程未退出前不改程序、成功替换与备份、启动失败回退、摘要不符/文件占用、数据保持及暂存清理。只运行独立fixture，不替换现用Aurora。
- 原登录40项、恢复25项和聊天展开/关闭/96帧原生裁剪回归通过。原登录验收随入口由Button转为MenuItem更新控件契约，功能断言保留。
- 已查看实际WPF展开条、菜单和更新可用/无发布包预览。采用ios-hig-design/widgetkit适用的层级、精简信息和状态原则，avoid-ai-design按app-component局部复查；无渐变、装饰性图标或介绍文字。本次没有冒充全平台可访问性验收。
- 脱敏JSON与PNG保存到`artifacts/more-functions/evidence/`；`verification.json`记录双包摘要及检查数，`server-online.json`记录完整真实下载，`server-verification.json`记录服务检查。未自动替换本机现用包。

首次构建因旧验收将TokenSettings当Button比较而失败，按新的MenuItem边界修正；安装fixture首次发现本机PowerShell未提供Get-FileHash，改用.NET SHA-256后四种安装路径通过。首次预览直接渲染子元素有父级偏移/透明底色，改用既有CapturePanel及明确窗口背景，后续预览已检查。

## 复验

从`win/`执行，所有输出使用任务独立目录。运行菜单专项前，将同版本自包含单文件复制为测试目录中的`download-fixture.exe`。

```powershell
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release -r win-x64 --self-contained true --artifacts-path <缓存>/build -o <产物>/app
rtk proxy powershell -NoProfile -File scripts/publish.ps1 -OutputDirectory <产物>/exe -ArtifactsPath <缓存>/single
rtk proxy <产物>/app/Aurora.exe --more-functions-smoke <独立测试目录>
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tests/ClientUpdateInstallerChecks.ps1 -OutputDirectory <另一独立目录>
rtk proxy <产物>/app/Aurora.exe --connection-smoke <登录目录>
rtk proxy <产物>/app/Aurora.exe --recovery-smoke <恢复目录>
rtk proxy <产物>/app/Aurora.exe --message-smoke <聊天目录>
```

后续发布递增csproj版本，将完整单文件和含版本/大小/SHA-256/`download_path`的清单上传服务器，经`scripts/server/deploy-client-updates.sh`验证后原子替换latest.json。清单只允许`updates/windows/<主.次.修订>/Aurora-win-x64.exe`，Mac标签/其他资产拒绝。

1.0.1曾在GitHub发布，实际匿名REST检查遇到限流；用户随后明确改为自有服务器及手动点击更新。1.0.2只发布到自有服务器，完全不查询GitHub；此前的1.0.1历史发布保留，未撤销。

## 解耦复查

通过，范围为菜单→既有登录/恢复、更新窗口→ClientUpdates→App进程交接，以及关闭/取消/暂存/备份路径。UI只提出明确操作；HTTP和暂存归更新适配器，更新窗口取消后不迟发安装；App拥有等待和进程启动，助手仅接收已验证文件和自身目标。App注入服务器URI，更新HTTP独立禁用Cookie与重定向；登录/启动只绑定窗口工厂，不调用检查。服务器静态入口与业务进程隔离，仅保留既有HTTP契约；业务程序集与持久数据未改变。检查实际diff和受影响调用方，无Core反向依赖、账号凭据共享或规划器侵入。功能测试与结构结论分开成立。

保留项：使用系统PowerShell及现有SSH隧道；隧道未连接时更新失败，不自动重连。五秒存活只证明初始启动，没有证明全部功能正确。安装目录无写权限、系统策略阻止助手或回退被占用时明确失败并保留备份/结果。只支持Windows x64，Mac未修改。

## 自有服务器部署

独立Nginx配置`scripts/server/aurora-updates.conf`在127.0.0.1:5284提供更新；其他请求保留Host/Origin/Authorization/Cookie透传至127.0.0.1:5286。原网关业务二进制、账号/额度/provider数据及80/443配置保持；只增加自身systemd端口drop-in。服务正常重启会使网站内存会话需要重登，桌面持久凭据不改。

2026-10-13部署成功，版本文件在`/opt/aurora-updates/windows/1.0.2/Aurora-win-x64.exe`，清单为`/opt/aurora-updates/windows/latest.json`。部署脚本先安装并验摘要，等待后端健康，再原子发布清单；只操作自己的上传路径、Nginx配置和端口drop-in，正在处理AI请求时不重启。失败恢复配置/清单，不用旧账本覆盖真实数据。

发布包167802556字节，SHA-256为`4FAD99D209085FD73D131C35BC8869C60719051FD83021D50FB8469268A24FF8`。本机通过既有SSH隧道，用生产ClientUpdates源码及旧版本1.0.0入口发现1.0.2、完整下载并通过大小/摘要/PE/x64/产品版本/单文件验证；当前1.0.2解析同一清单返回已是最新。下载验证未发送账号凭据，结束后暂存清理。

生产复查：Nginx和网关active，新增监听仅127.0.0.1:5284/5286；health为ok；未认证令牌查询401，跨站登录POST403，更新目录越界404。业务二进制仍为`aurora-gateway-upload-all-features-20261013-6059aa6`，既有Nginx文件与账号/额度/provider文件摘要保持，原80/443入口保持。现有SSH隧道恢复连接后保留供用户使用。

首次端口调整的受保护备份位于`/var/backups/aurora-updates/aurora-client-update-1-0-2-a813`（root 0700）；其中保存部署前摘要、健康及发布回执，本次之前不存在自己的Nginx配置和端口drop-in。需要回到原回环5284时，在确认没有活动AI请求后，通过SSH以sudo执行以下顺序，避免Nginx与网关争抢端口；这是恢复操作说明，本轮未执行恢复：

```bash
rm -- /etc/nginx/conf.d/aurora-updates.conf
nginx -t
systemctl reload nginx
rm -- /etc/systemd/system/aurora-gateway.service.d/aurora-update-host.conf
systemctl daemon-reload
systemctl restart aurora-gateway.service
curl --fail http://127.0.0.1:5284/health
```

上述恢复会暂时停止更新入口，并使网站会话重新登录；不删除已发布版本文件、不覆盖任何用户数据。后续发布不需重启网关：准备`Aurora-win-x64.exe`、`package.sha256`、`latest.json`及两个server脚本/配置，上传到新的`/home/ubuntu/aurora-client-update-<唯一标识>`，运行`sudo bash <上传目录>/deploy-client-updates.sh <上传目录>`。脚本拒绝覆盖既有版本包和备份目录。清单示例（尺寸与摘要必须按实际新包计算）：

```json
{"tag_name":"v1.0.2","draft":false,"prerelease":false,"assets":[{"name":"Aurora-win-x64.exe","size":167802556,"digest":"sha256:4fad99d209085fd73d131c35bc8869c60719051fd83021d50fb8469268a24ff8","download_path":"updates/windows/1.0.2/Aurora-win-x64.exe"}]}
```
