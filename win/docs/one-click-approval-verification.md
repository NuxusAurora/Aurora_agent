# 一键批准 · 2026-10-14

## 2026-10-18 脚本确认风险标注

Windows 2.0.15区分需要审查的脚本执行与已识别的重大风险。截图中的`node render-check.js`进入执行类；已只读检查该文件，主流程为Puppeteer启动本机浏览器、读取SVG、生成preview.png并统计像素，没有发现脚本主文件中的删除或系统修改操作，未运行或修改用户项目。客户端当前只检查PowerShell调用结构，不审查JavaScript、依赖包或SVG内容，因此继续保留单次确认。

`ToolApproval.RiskLevel`由Tools本地分类传入，默认Severe兼容原构造；程序/脚本/动态调用、未知命令及解析失败标为Unassessed，窗口显示“需要确认：”和具体未核验说明。磁盘、删除及系统类仍显示“重大风险：”；危险操作与node混合时仍按危险类别优先。非空Risk仍强制人工回调，风险级别只影响显示，不进入一键批准决策，也不是模型可填字段。关闭、拒绝、取消和默认拒绝焦点保持。

新增回归先复现node仍被标为Severe，修复后完整原生回归231项通过，包含9项真实运行时分类与零执行检查；危险样本只解析并拒绝，没有执行。已排队并入main `1e9ee7793871f7da51c7ea19fc06a6df7b8cb93b`，该实际提交再次通过231项回归及本任务提交差异检查，保留其他任务workbook已有空白。单文件审批探针16项通过，包含真实运行时node分类、未判定确认文案、关闭、取消和默认拒绝；两种确认截图已目检，文案可读且没有截断。证据集中`win/artifacts/approval-risk-level-20261018/`。

直接代码及解耦复查通过，限Tools检查→只读审批记录→WPF显示：Tools拥有风险级别和说明，窗口不解析命令或决定自动批准；审批策略及执行器生命周期未改变。无新增持久状态、外部依赖或Core/Protocol反向引用，保留旧构造及普通命令行为。不对任意Node/Python程序作安全保证。

正式候选`2.0.15+1e9ee77`为216925873字节，SHA-256 `4BCDFA75E8F1F535D92EEDE10645927FCF7A57FD1BD946057218C9E1E9AB893E`，同一EXE通过原生工具29项、连接54项、消息界面及上述16项审批检查；候选、全部探针证据、Stage交付目录和main回归日志已保存。验证样本从一开始放在程序目录外的独立缓存，未放宽路径保护。

首次安装曾因正常退出阶段超时31.33秒停止，`program_replaced=false`，当时未开始备份和替换，旧2.0.14文件摘要保持。失败回执在本证据目录的installation子目录，未完成受限目录`client-install-baa2d84800da48379dab00dcad089a1a`按规则保留，未纳入完整备份清理。

用户随后确认已退出并明确要求继续安装2.0.15，复用同一已验证delivery执行`install-client-candidate.ps1`成功，无需重建或重跑成功测试。正式目录`C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`已为`2.0.15+1e9ee77`，PID40772窗口可见、响应正常；安装后独立复核版本、正式路径、进程和SHA-256均匹配候选。完整程序/数据备份位于受限目录`client-install-27309adc5e734f2a89e3ea3ec2bf08ed`，启动前ClearDesk数据摘要保持一致。两份完整可恢复备份保留策略成功，保留本次及2.0.14备份`client-install-5a9d411d67f34e39a1e2c9a23aed3875`；安装、备份保留和后续健康回执在installation-resumed-20261018子目录。源码未再修改，未部署服务器；交接保存后清理本任务临时缓存及登记。

## 2026-10-18 普通PowerShell误报复查

Windows 2.0.14将Shell风险分类收口到`ShellRiskInspection`。新增内嵌`ShellRiskInspection.ps1`按PowerShell AST中的实际命令、参数和重定向检查；注释、字符串、文件名不会被当成命令，删除范围只看本条删除调用。修复读取`.ps1/.exe`、读取Windows/Program Files目录、输出/搜索危险关键词、另一条调用的通配符造成的误报，并补充已审查的常见只读命令和别名（例如Format-Wide、Get-Member、Get-PSDrive、Out-Null、gi/gcm/sls）。有明确本地目标的既有文件操作仍可一键批准，无法确定目标的写入不自动放行。

分类始终在本地审批前进行，开关关闭时保留普通确认但不误标磁盘风险。真正磁盘/分区/启动、安全配置、递归/通配符删除、关键路径写入、链接目标、嵌套命令、动态执行、脚本块转换、成员方法/赋值、命令覆盖及解析失败仍需人工确认。整个脚本先完成分类及确认，前半段普通命令不能提前执行。未知程序或复杂形式保留确认，没有按Get-*等前缀泛化放行。

原文只作为Base64数据传给本机解析器，不调用待检脚本。内嵌可信检查程序和原文数据分别在JSON字段内经stdin传输，固定启动程序仅运行内嵌检查器；避免8000字符原文经过多层编码后超过Windows命令行上限。ShellTool复用原进程树、超时、取消和输出限制，stdin可选参数只由检查器使用，实际命令不接受新增模型字段。

已先复现旧版拒绝读取普通脚本文件；初版171项通过后，直接代码复查发现需保守处理的ForEach-Object方法参数缩写、间接脚本块及成员赋值，新增回归后修正。最终222项完整原生回归通过（包含91项新增Shell专项）：普通样本真实运行、约8000字符原文、默认关闭、取消和原进程树测试；危险新增样本仅解析并传入拒绝的审批回调，断言完整原文及零执行，未执行破坏性命令。专项可执行`dotnet run --project win/tests/Aurora.ToolChecks/Aurora.ToolChecks.csproj -c Release --artifacts-path <独立构建目录> -- --shell-risk <独立数据目录>`。

解耦复查通过（Tools内部检查→审批→Shell执行及WPF状态）：AST分类与封闭风险说明只在Tools内，UI和Protocol不认识解析细节；原文/检查资源不由模型替换，测试只向Aurora.ToolChecks开放内部检查入口以免执行危险样本。无新增共享可变状态或反向引用；stdin、取消、解析失败及默认手动确认均有证据。保留项：这仍是保守本地检查，不是OS沙箱，也不证明所有PowerShell代码安全。设计核对参考[ForEach-Object成员调用](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/foreach-object?view=powershell-5.1)与[动态参数发现](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/about/about_functions_advanced_parameters?view=powershell-5.1#dynamic-parameters)。证据目录`win/artifacts/shell-risk-audit-20261018/`。

已排队并入main `25ed51bfe0e83c6edb832f79f5a843d5a828c975`，在主工作区实际提交再次通过222项完整原生回归和提交差异检查。正式单文件`2.0.14+25ed51b`为216917681字节，SHA-256 `2C018C5C6D9BB7199FCD939F9B909C172E1685F7621652ADD81DD3722310B7BF`；同一载荷通过原生工具29项、登录54项、既有消息界面和12项审批WPF/内嵌解析器检查，包含真实只读Shell执行。危险确认截图已目检，审批样本从开始即置于独立缓存，未放宽程序路径保护。

已使用`install-client-candidate.ps1`完成正式本机安装并启动2.0.14，PID25572响应且窗口可见，程序摘要与载荷一致，启动前ClearDesk数据摘要保持；受限ACL完整备份为`client-install-5a9d411d67f34e39a1e2c9a23aed3875`，两份完整可恢复备份保留策略成功。未部署服务器或改动用户SVG项目。源码与交付记录进入同一main流程，任务worktree及临时构建缓存随后清理。

## 2026-10-18 Format输出命令误报修复

Windows 2.0.13修复普通输出命令被误判为磁盘格式化：原正则词边界把`Format-Table`、`Format-List`的连字符视作`format`结束。现在`format`/`Format-Volume`分支要求后续不能是命令名字符或连字符，完整普通命令不再进入磁盘重大风险；没有新增全局放行或执行器旁路。`ShellRiskInspection`原有AST检查、普通操作风险告知、默认逐次审批和未知命令确认保持。

先以旧规则复现真实`Get-Item ... | Format-Table`被拒绝；修复后131项原生工具回归通过。新增15项覆盖`Format-Table`/`Format-List`、大小写、`ft/fl`、用户截图完整只读命令和关闭一键批准后的普通确认；`format`/`FORMAT.COM`/反引号形式、`Format-Volume`/模块限定形式、清盘/删除分区及与普通Format命令混合的危险脚本仍进入单次确认。危险样本使用拒绝回调，仅核验分流和完整原文，未执行破坏性命令。

直接代码及解耦复查通过（SevereRisk→NativeToolRuntime→ApproveAsync）：只改变既有风险分类中的format命令词边界，分类/审批/执行职责与依赖方向保持，无新增状态、接口、订阅或取消清理责任；危险分支先确认再执行，拒绝、关闭、取消和未知AST原有回归通过。当前无可操作审查发现；保留既有保守文本筛查与AST检查，不声称识别所有潜在危险。持久证据`win/artifacts/format-risk-20261018/`。

源码已排队并入main `8ff0b8a1437a37c1cf4be3218ea7eb5ccb7d2f83`，主工作区该提交再次通过131项原生工具回归和提交差异检查。正式自包含单文件`2.0.13+8ff0b8a`为216909489字节，SHA-256 `4F45758324A4EA8EB12B6763AF576ED23A3B8BAF41764C52C5E6E5FA3FDBCC5C`；同一载荷通过原生工具29项、登录54项、既有消息界面及11项审批WPF检查，真实危险确认截图已目检。首次审批样本位于程序目录内而触发路径保护，改到独立缓存后专项通过；成功的基础检查按相同载荷摘要复用，未重建或放宽规则。

已使用`install-client-candidate.ps1`备份、安装并启动正式目录的2.0.13，PID34984响应且窗口可见，程序摘要与候选一致，启动前数据摘要保持；受限ACL完整程序/数据备份为`client-install-5617b048ecff44628891244b6ebce149`，两份完整备份保留策略成功。未部署服务器或执行真实破坏性操作；普通命令在关闭一键批准时仍保留原有普通确认，不显示磁盘重大风险。

## 2026-10-15 普通操作免聊天确认

`GatewayPlanner`通过只读`approvalEnabled`委托，在每一轮模型请求的Conversation中发送当前客户端审批状态。开启时要求已授权任务内普通步骤直接调用工具并验证，不再在聊天反复询问是否执行/继续；真正高风险和无法排除重大风险的操作仍交给本地独立审批窗口。缺少必要信息、目标不清或需要新增授权仍可询问。关闭时恢复客户端逐次审批，聊天不再重复索取同一操作权限。

App为Light/Pro及项目独立会话注入同一客户端策略的只读查询；不新增协议字段、网关部署或持久化模式，兼容现有网关。本次不放宽本地Shell风险筛查、路径保护或拒绝策略。

验证：AgentLoop 136项通过，新增5项覆盖双模式开启状态/执行中关闭及默认关闭；NativeToolChecks 116项通过，包括普通读写与Shell自动放行、高风险批准/拒绝及取消。本次直接调用链解耦复查通过：Tools独占开关，Planner只读状态，App组合，无Core/Protocol反向依赖或模型可写模式。模型措辞属于指令约束，自动化验证的是实际出站请求和本地执行策略，不代表所有模型输出均已人工验收。

交付：源码`9a7f9e3`已在main，main实际提交重新通过136项检查；自包含候选通过native-tools/connection/message基础探针及11项approval探针。首次approval输出在程序目录内，外部样本被程序路径保护正确拒绝；将输出改到独立缓存后同一EXE通过，未放宽任何保护。证据集中`win/artifacts/approval-direct`。

正式目录已安装并启动`2.0.6+9a7f9e3`，PID37392响应且窗口可见，程序摘要与候选一致，启动前数据摘要不变；旧程序和ClearDesk数据已验证备份到受限ACL的`%LOCALAPPDATA%/AuroraDeploymentBackups/client-install-d47f6aaa5d394d859cf3040baf7b9d0a`。未部署服务器。现有workbook记录同一origin/main此前TLS推送失败且等待明确重试，本次未自动重试该远端；本地提交保留。后续仅在用户明确要求重试后同步远端。

### 后续服务器交付（2026-10-15）

用户明确要求更新服务器后，源码正常推送至origin/main成功；复用同一已验证2.0.6候选，无重复构建或替换本机。上传至111.229.103.70并仅执行一次固定Windows发布入口。PowerShell因Nginx成功的syntax-ok标准错误输出中断本地回执采集，未重复部署；只读核查确认正式latest为v2.0.6、216839855字节、SHA256 `8673643874e770c448257ed82a05fe1149f30214e4711eb1b34e38e988742c04`，受保护cleanup.json状态verified，保留2.0.1/2.0.6并删除2.0.0，nginx/aurora-gateway均active。清理回执只能在发布前全部摘要/健康验收通过后生成，确认服务器已完成此次发布。

发布证据：`win/artifacts/client-updates/2-0-6-approval-20261015`；服务器备份`/var/backups/aurora-updates/aurora-client-update-2-0-6-approval-20261015`。完整下载入口`https://nuxusaurora.cn/updates/windows/2.0.6/Aurora-win-x64.exe`；未生成差分，旧客户端使用完整包。未重启或安装本机客户端，未修改网关业务和Mac。

## 行为与入口

展开聊天→更多功能→「一键批准：已关闭」，一次点击开启，再点关闭。默认关闭，只有本次程序运行有效；关闭主窗口时清除。不持久化、不增加模型工具或协议字段。

启用时显示文件覆盖、私人数据上传、外部副作用及取消不能回滚的风险；普通外部文件、透明的常用 PowerShell、网络、桌面、浏览器及图片上传自动批准，执行前显示具体类别风险并留在聊天记录。输入草稿保留，可在任务执行期间关闭开关。

磁盘/分区/启动/备份破坏、递归或通配符删除、系统安全设置、关键系统目录写入及有明确危险描述的 UI 操作继续单次确认，显示原话、完整操作及风险，拒绝/关闭不执行，取消关闭确认窗口。有明确目标的单文件删除可以自动执行。

终端先本地风险筛查，再用 Windows PowerShell AST 解析原文；解析阶段仅处理 Base64 编码的数据，不执行原命令。未知程序、动态调用、函数覆盖、成员方法或解析错误无法排除重大风险，仍需确认。检查不是 OS 沙箱，GUI/网页语义及所有潜在恶意内容不能被穷尽识别。默认保护路径、严格参数、真实目标、超时、取消和操作结果验证继续有效。保留确认不等于自动禁止操作。

## 源码与复验

- `src/Aurora.Tools/ToolApprovalPolicy.cs`：本地运行状态、重大风险筛查、风险告知/人工确认分流；`ShellRiskInspection.cs`：仅解析的 PowerShell 检查。
- `NativeToolRuntime.cs`：验证与目标描述后接入策略，告知/审批后再次检查取消及路径；未注入策略的旧调用方保持原有行为。
- `src/ClearDesk.Desktop/MainWindow.ToolApproval.cs`：菜单开关与风险聊天；`App.xaml.cs`：组合回调，等待 UI 渲染；`ToolApprovalWindow.xaml.cs`：单次严重风险提示。
- `tests/Aurora.ToolChecks/OneClickApprovalChecks.cs`：真实文件与终端、替换桌面/图片适配器、拒绝、关闭开关、取消及通知失败。
- `--approval-smoke`：隔离 WPF 菜单/风险记录、运行中关闭、严重批准/拒绝/取消以及截图。

在项目根运行，使用新的任务专属目录，不替换现用客户端：

```powershell
rtk proxy dotnet run --project win/tests/Aurora.ToolChecks/Aurora.ToolChecks.csproj -c Release --artifacts-path <工具构建目录> -- <新的测试目录>
rtk proxy dotnet build win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <桌面构建目录>
<桌面构建目录>/bin/ClearDesk.Desktop/release/Aurora.exe --approval-smoke <新的UI测试目录>
```

## 验证与交接

已完成 Windows 功能与主代理代码复查。原生工具回归105项、WPF专项9项及Release编译通过；已检查菜单、风险聊天和严重确认实际渲染。危险命令测试仅验证拒绝前的分流，未执行格式化、真实系统删除或安全设置破坏。GUI/图片政策检查使用替换适配器，不代表真实网站上传或全桌面操作验收。未调用真实供应商模型。

证据：`win/artifacts/evidence/one-click-approval/`（生成物不入Git）；工具/主分支回归JSON、WPF检查与菜单/聊天/确认PNG集中保存。功能开发阶段未发布/安装；后续1.0.6服务器发布及本机保持见下节，实际安装仍待用户手动验收。

解耦复查通过，范围为 Tools 审批策略→运行时→App组合→WPF及直接测试调用方。状态由策略实例拥有，UI只调用开关，通知与批准委托可以替换，模型不能修改模式；Protocol/Core无新反向依赖，恢复内核未改动。Windows PowerShell解析和平台适配器是必要依赖；旧运行时构造保持兼容。

## 1.0.6 服务器发布（2026-10-14）

已从干净已提交源码`4cf70ab`构建并发布1.0.6到111.229.103.70，仅客户端更新包及清单；不包含其他任务未完成改动。源码已正常推送Aurora_agent。候选与全部证据保留在`artifacts/client-updates/1-0-6-approval-20261014-6a21/`。

完整自包含Windows x64单文件包167917244字节，SHA-256为`e4fdab5ecb595082cee6918226044023d94057acdf7765774fc31190cd8438a0`。清单`https://111.229.103.70/updates/windows/latest.json`已为v1.0.6，实际包路径`/opt/aurora-updates/windows/1.0.6/Aurora-win-x64.exe`。发布回执与受保护备份在`/var/backups/aurora-updates/aurora-client-update-1-0-6-approval-20261014-6a21/`，清理回执verified，保留1.0.5及1.0.6；没有更早版本需删除。

候选9项审批WPF、34项菜单/更新、23项隔离安装助手以及3项生产包解析/校验通过，实际风险提示预览已检查。候选完整包通过生产ClientUpdates的大小/摘要/x64/产品版本/单文件校验；服务器部署回执确认包摘要、原子清单及服务健康。未交接真实安装助手。

两次连续HTTP完整下载未完成：最初隧道遇SocketException10054后本机5284监听消失；公网HTTPS下载约40%遇unexpected EOF，临时暂存已清理。未重连或重启隧道，没有重复部署。用户随后明确「不用回读」，已停止SCP文件回读并删除未完成本地文件；完整服务器读回按用户要求免除，实际下载与安装仍待用户验收。网络中断时更新会明确失败并保留旧版，不把发布回执当作实际安装成功。

本机仍为1.0.5/PID11088，运行路径`artifacts/more-functions/exe/Aurora.exe`，版本、167896764字节及SHA-256`6be0112db995648299217fbcc5b72d6044896b6d5e01fa02511dd3562939d95b`均保持；现用`artifacts/app`和`artifacts/exe`两个旧文件摘要也保持。没有替换/关闭/重启现用客户端或点击安装。网关PID3483525/current保持，provider/tokens及既有Nginx全部文件摘要保持，health=ok，业务程序集未更新。没有读取或写入本机账号、对话、记忆等运行数据。

用户下一步：更多功能→更新，确认1.0.6，手动「安装并重启」；安装后在更多功能开启一键批准。实际更新安装及用户数据可用性待用户验收。一键批准默认关闭；启用后普通操作告知风险并自动批准，重大破坏/未知命令单次确认，开关仅本次运行。源码边界未变化，沿用前节已通过的解耦结论。
## 2026-10-18 确认窗口遮挡与等待状态（2.0.17）

用户报告 SVG 动画任务约半小时停在“正在执行命令”。只读现场检查确认：任务记录最后一步 `run_shell` 为 pending，正式 Aurora 没有命令子进程；同进程存在主窗口和一个可见确认窗口，但两者原生 Owner 都为零，主窗口的 Z 顺序位于确认窗口之前。待确认内容为 Node 预览检查，SVG 文件已成功写入和修改；此时尚未启动该条命令，110 秒的命令超时尚未开始。没有代替用户批准脚本，也没有修改审批分类。

`ToolApprovalWindow` 在主窗口可见时设置 WPF Owner，按 Owner 居中并绑定其置顶属性；激活主窗口不能将确认窗口盖住。继续采用非模态单次确认，主窗口的取消操作可用，默认焦点为拒绝，关闭/取消仍不授予权限。`ILocalToolRuntime` 增加带局部进度回调的兼容重载；`NativeToolRuntime` 分别报告执行门锁等待、检查、真正进入人工确认和开始执行。`GatewayPlanner` 将确认等待呈现为“等待你确认操作…”，获批后才显示具体执行状态；回调绑定当前请求，取消后不发布旧进度。旧运行时实现可继续使用原重载，不修改网络协议、用户数据格式或工具审批策略。

旧实现已由确认窗口归属断言复现失败。开发验证通过 238 项原生工具检查（新增 7 项覆盖等待期间无副作用、批准/拒绝/取消、共享门锁和自动批准的真实阶段）、150 项任务循环检查（含局部阶段转为短状态），以及 20 项确认窗口 WPF 交互检查（包含真实原生 Owner、主窗口重新激活后的 Z 顺序及动态取消置顶）；截图已目检。主分支实际功能提交 1011962 复验 238/150 项通过，后续只改探针的 98fdd95 在 main 上重新构建并通过 20 项审批探针及正常退出。最终自包含候选从该提交构建，使用 `scripts/validate-approval-candidate.ps1` 执行基础原生工具/连接/消息及审批、流式插话、本机 API 六组，全部通过，48.92 秒。持久证据保存于 `win/artifacts/shell-stall-20261018/`。

首次正式候选的基础检查和 20 项审批断言通过，但审批测试进程退出超时，未批准安装。独立重现后，用任务缓存内的 dotnet-stack 读取隔离测试进程，确认线程在 `Dispatcher.ShutdownImpl → HwndMouseInputProvider.Dispose → WispTabletDeviceCollection → PenThreadWorker.WorkerGetTabletsInfo` 等待硬件枚举；探针日志显示 `application-exit` 已触发。仅在 `ToolApprovalProbe.RunAsync` 创建窗口前设置 [WPF 官方触控禁用开关](https://source.dot.net/PresentationCore/MS/Internal/CoreAppContextSwitches.cs.html)，该探针只验证鼠标/键盘交互；正式启动和其他运行模式不设置该开关。修改后相同自包含构建参数的审批探针 20 项通过，正常退出码为 0。原失败记录、生命周期日志和线程栈保留，未把断言通过但进程未退出计作完成。

解耦复查通过，限本次直接调用链：Protocol 仅声明封闭阶段和兼容回调契约；Tools 拥有审批/执行时序及门锁，不依赖 WPF；Planner 只映射短状态且保留请求取消保护；窗口拥有 Owner/置顶绑定，不修改会话或执行器状态。没有全局进度事件、持久订阅或新增模型权限。Shell 原有执行超时和 Windows Job 清理未改；未调用收费模型，未部署服务器。

正式本机交付完成：2.0.17+98fdd95，自包含 EXE 244946479 字节，SHA256 `26C618B0705510B359A8CE254D862443FA7BDA5CBBFFC2DC2F6A1E29D80C4868`。候选、批准与 Stage 交付使用同一载荷；既有安装脚本正常退出旧版、完整备份后更新正式目录，PID33364 窗口可见、响应正常，独立复核版本/路径/摘要匹配，启动前账号/项目/对话/设置数据摘要保持。安装耗时 51.40 秒，受限备份 `client-install-0387bebf0e2e422d957ca4628406f560` 与上一份 `client-install-bd2f054fbb99405db43ba74cbc7a35f2` 均通过保留校验，只清理更旧的完整安装备份。安装及保留回执在本证据目录 `install/`，旧候选验收失败证据保留。正式启动仍使用原触控输入设置；没有替用户运行 SVG 项目的脚本或自动批准待确认操作。源码已正常推送 origin/main；交接保存后归档本任务工作区并清理任务缓存，持久证据及最终候选/交付保留。
