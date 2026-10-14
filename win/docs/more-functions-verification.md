# 更多功能与客户端更新（2026-10-13）

## 当前实现

聊天展开后右上角显示「更多功能」，登录/恢复移入原生下拉项，追加更新、重启、关闭。沿用深色面板、系统字体和清楚的焦点/悬停/禁用状态，360宽度仍完整显示两个档位和入口。关闭和重启先取消活动请求并走窗口原有清理；重复重启不会启动多个候选进程，启动失败保留原窗口。

用户最新要求release改放自有服务器111.229.103.70，复用SSH隧道。客户端1.0.2只在点击「更多功能→更新」时检查和下载，不在登录或启动时自动更新。地址取已保存的网关服务器地址，未配置时用`http://127.0.0.1:5284/`；更新只读取同来源`updates/windows/latest.json`和受约束的版本路径，不发送Aurora账号或令牌。HTTPS与本机回环HTTP允许，公网HTTP、跨来源/任意路径不允许。不存在发布包、网络错误和已是最新分别显示真实状态。新版本通过「安装并重启」开始下载，可取消；大小/SHA-256/x64/Aurora版本/完整单文件标记均校验后才交接。

安装助手在`%TEMP%/AuroraUpdates/<uuid>/`就绪后，当前应用才正常关闭。助手等待旧进程退出，再仅替换原路径的Aurora.exe，旧程序保留为同目录`Aurora.previous-<uuid>.exe`；不触碰账号、聊天、记忆、组件或网关数据。新程序在五秒内退出时尝试还原备份。结果在`%LOCALAPPDATA%/AuroraUpdates/last-update.json`，临时目录结束后删除；安装后旧松散DLL不删除，更新包必须是完整单文件。

源码入口：`MainWindow.xaml`/`MainWindow.MoreFunctions.cs`；登录与恢复复用原入口；`UpdateWindow.xaml(.cs)`拥有取消源和状态；`ClientUpdates.cs`拥有发布契约、下载、验证及暂存；App组合`ApplicationLifecycle.cs`与内嵌`Assets/ClientUpdateInstaller.ps1`。Core、Protocol、规划器和封存恢复内核未修改。

## 验证与证据

- Release完整包和Windows x64自包含单文件构建通过，无警告。产物为`artifacts/more-functions/app/Aurora.exe`及`exe/Aurora.exe`。
- 33项实际WPF/替换HTTP检查通过：菜单内容/名称/宽度、Escape/二次点击/收起、原登录路由、真实禁用状态、版本选择/拒绝降级、错误/重试、检查与下载取消、摘要/大小/产品版本/单文件校验，以及活动请求下关闭/重启/失败保留与去重。
- 23项真实安装助手检查通过：就绪握手、旧进程未退出前不改程序、成功替换与备份、启动失败回退、摘要不符/文件占用、数据保持及暂存清理。只运行独立fixture，不替换现用Aurora。
- 原登录40项、恢复专项和聊天展开/关闭/96帧原生裁剪回归通过。原登录验收随入口由Button转为MenuItem更新控件契约，功能断言保留。
- 已查看实际WPF展开条、菜单和更新可用/无发布包预览。采用ios-hig-design/widgetkit适用的层级、精简信息和状态原则，avoid-ai-design按app-component局部复查；无渐变、装饰性图标或介绍文字。本次没有冒充全平台可访问性验收。
- 脱敏JSON与PNG保存到`artifacts/more-functions/evidence/`。服务器发布及隧道实测由下方部署记录补充；未自动替换本机现用包。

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

1.0.1曾在GitHub发布，实际匿名REST检查遇到限流；用户随后明确改为自有服务器及手动点击更新，因此1.0.2不再从GitHub读取更新。GitHub旧发布去向在部署回执中记录，不冒称已经撤销。

## 解耦复查

通过，范围为菜单→既有登录/恢复、更新窗口→ClientUpdates→App进程交接，以及关闭/取消/暂存/备份路径。UI只提出明确操作；HTTP和暂存归更新适配器，更新窗口取消后不迟发安装；App拥有等待和进程启动，助手仅接收已验证文件和自身目标。检查实际diff和受影响调用方，无Core反向依赖、账号凭据共享或规划器侵入。功能测试与结构结论分开成立。

保留项：使用系统PowerShell及现有SSH隧道；隧道未连接时更新失败，不自动重连。五秒存活只证明初始启动，没有证明全部功能正确。安装目录无写权限、系统策略阻止助手或回退被占用时明确失败并保留备份/结果。只支持Windows x64，Mac未修改。

## 自有服务器部署

独立Nginx配置`scripts/server/aurora-updates.conf`在127.0.0.1:5284提供更新；其他请求保留Host/Origin/Authorization/Cookie透传至127.0.0.1:5286。原网关业务二进制、账号/额度/provider数据及80/443配置保持；只增加自身systemd端口drop-in。服务正常重启会使网站内存会话需要重登，桌面持久凭据不改。

更新文件在`/opt/aurora-updates/windows/1.0.2/`，清单在同根latest.json；版本文件先安装并验摘要，最后原子发布清单。部署脚本只操作自己的上传路径、Nginx配置和端口drop-in；正在处理AI请求时不重启。失败恢复配置/清单，不用旧账本覆盖真实数据。生产验证与恢复命令由实际部署后补充。
