# 更多功能与客户端更新（2026-10-13）

## 当前实现

聊天展开后右上角显示「更多功能」，登录/恢复移入原生下拉项，追加更新、重启、关闭。沿用深色面板、系统字体和清楚的焦点/悬停/禁用状态，360宽度仍完整显示两个档位和入口。关闭和重启先取消活动请求并走窗口原有清理；重复重启不会启动多个候选进程，启动失败保留原窗口。

更新源为公开的 `NuxusAurora/Aurora_release`，Windows使用`main`分支的`v主.次.修订`正式Release与`Aurora-win-x64.exe`。客户端版本为1.0.1。检查不发送Aurora账号或令牌；不存在发布包、网络错误和已是最新分别显示真实状态。新版本通过「安装并重启」开始下载，可取消。SHA-256、大小、固定仓库HTTPS地址、Windows x64 PE、Aurora产品版本和.NET单文件标记均校验后才交接。

安装助手在`%TEMP%/AuroraUpdates/<uuid>/`就绪后，当前应用才正常关闭。助手等待旧进程退出，再仅替换原路径的Aurora.exe，旧程序保留为同目录`Aurora.previous-<uuid>.exe`；不触碰账号、聊天、记忆、组件或网关数据。新程序在五秒内退出时尝试还原备份。结果在`%LOCALAPPDATA%/AuroraUpdates/last-update.json`，临时目录结束后删除；安装后旧松散DLL不删除，更新包必须是完整单文件。

源码入口：`MainWindow.xaml`/`MainWindow.MoreFunctions.cs`；登录与恢复复用原入口；`UpdateWindow.xaml(.cs)`拥有取消源和状态；`ClientUpdates.cs`拥有发布契约、下载、验证及暂存；App组合`ApplicationLifecycle.cs`与内嵌`Assets/ClientUpdateInstaller.ps1`。Core、Protocol、规划器和封存恢复内核未修改。

## 验证与证据

- Release完整包和Windows x64自包含单文件构建通过，无警告。产物为`artifacts/more-functions/app/Aurora.exe`及`exe/Aurora.exe`。
- 33项实际WPF/替换HTTP检查通过：菜单内容/名称/宽度、Escape/二次点击/收起、原登录路由、真实禁用状态、版本选择/拒绝降级、错误/重试、检查与下载取消、摘要/大小/产品版本/单文件校验，以及活动请求下关闭/重启/失败保留与去重。
- 23项真实安装助手检查通过：就绪握手、旧进程未退出前不改程序、成功替换与备份、启动失败回退、摘要不符/文件占用、数据保持及暂存清理。只运行独立fixture，不替换现用Aurora。
- 原登录40项、恢复专项和聊天展开/关闭/96帧原生裁剪回归通过。原登录验收随入口由Button转为MenuItem更新控件契约，功能断言保留。
- 已查看实际WPF展开条、菜单和更新可用/无发布包预览。采用ios-hig-design/widgetkit适用的层级、精简信息和状态原则，avoid-ai-design按app-component局部复查；无渐变、装饰性图标或介绍文字。本次没有冒充全平台可访问性验收。
- 脱敏JSON与PNG保存到`artifacts/more-functions/evidence/`。真实公开下载与发布状态由发布后回执补充；未更新本机现用包或生产网关。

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

后续发布必须同步递增csproj版本，使用相同版本的`v`标签，并上传完整自包含单文件和SHA-256。仓库`latest`是全局的，Mac按根RUNBOOK使用`make_latest=false`；Windows拒绝Mac标签/错误资产，不安装到另一个平台。

## 解耦复查

通过，范围为菜单→既有登录/恢复、更新窗口→ClientUpdates→App进程交接，以及关闭/取消/暂存/备份路径。UI只提出明确操作；HTTP和暂存归更新适配器，更新窗口取消后不迟发安装；App拥有等待和进程启动，助手仅接收已验证文件和自身目标。检查实际diff和受影响调用方，无Core反向依赖、账号凭据共享或规划器侵入。功能测试与结构结论分开成立。

保留项：使用系统PowerShell、公开GitHub发布源以及受信任发布者；五秒存活只证明初始启动，没有证明新版本所有功能正确。安装目录无写权限、系统策略阻止助手或回退也被文件占用时明确失败并保留备份/结果，不能声称已安装。当前单文件平台仅Windows x64；本任务不修改Mac或部署网关。
