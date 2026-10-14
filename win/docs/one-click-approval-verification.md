# 一键批准 · 2026-10-14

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

证据：`win/artifacts/evidence/one-click-approval/`（生成物不入Git）；工具/主分支回归JSON、WPF检查与菜单/聊天/确认PNG集中保存。未发布或安装，本机现用客户端保持；后续发布需按服务器流程制作独立候选，用户手动更新后验收。

解耦复查通过，范围为 Tools 审批策略→运行时→App组合→WPF及直接测试调用方。状态由策略实例拥有，UI只调用开关，通知与批准委托可以替换，模型不能修改模式；Protocol/Core无新反向依赖，恢复内核未改动。Windows PowerShell解析和平台适配器是必要依赖；旧运行时构造保持兼容。

## 1.0.6 服务器发布准备

用户要求只发布服务器、本机保留旧版自行安装。基线为服务器1.0.5、本机运行1.0.5/PID11088；源码版本递增为1.0.6，Release编译通过。候选及证据保存到`artifacts/client-updates/1-0-6-approval-20261014-6a21/`，构建缓存独立；需完成已提交源码的单文件构建、审批/菜单/安装助手检查和服务器读回后记录实际发布结果，当前准备记录不表示已发布。
