# Token提醒与图标整圈旋转（2026-10-13）

已取消按整段输入的字节预估/最大输出要求最低余额的门槛。余额为正可请求，模型输出采用供应商声明上限；按真实供应商用量结算，最后一笔可超过剩余额度，耗尽后新付费请求仍拒绝。未知账单最多扣除当时锁住的剩余额度，记录仍标注估算；不伪造真实用量，不赠送额度。

个人网页 `/client/#usage` →「低额度提醒」→ 保存。默认10000 Token，整数0..1000000000000；0关闭。设置归当前账号绑定的额度，账号登录、API key与旧令牌共用，原额度/用量/身份不变。桌面启动、请求结束及30秒轮询读取快照，查询10秒超时。余额低于或等于设置值时在Aurora上方显示深灰气泡；「隐藏」持续到本次运行内余额恢复、阈值/账号改变，或右键图标→「显示 Token 提醒」。网络失效隐藏旧快照，不写聊天/记忆。临时预留不当作真实耗尽。

点击标志展开聊天的角块旋转改为完整360°，保留360ms节奏、快速重复点击衔接、思考优先及关闭清理；light/pro共用路径。桌面气泡通过DesktopLayer放在Explorer之上、普通应用之下，跟随聊天可见顶部，不改变聊天HWND分配尺寸、裁剪或持久布局。

## 源码与边界

- `src/Aurora.Gateway/TokenLedger.cs` 原子保存 `tokens.json` 新可选 `reminder_threshold` 字段；旧数据默认10000。Engine只调用 `ReserveRequest`，不读取提醒设置；原精确 `Reserve` 保留。
- `ClientAccess.UpdateReminder`及 `PUT /client/reminder` 只使用个人Cookie复验后的额度身份，要求Origin/CSRF，禁止额外字段和HTTP选择其他额度。
- `GET /v1/token-reminder` / Protocol的 `TokenReminderSnapshot` 独立查询；原 `TokenInfo` 登录/令牌JSON形状保持，旧网关404时不显示提醒。
- `MainWindow.TokenReminder.cs`独立显示/隐藏/取消和代次；App注入查询，`DesktopLayer.Popup.cs`只拥有原生层级绑定。关闭解除轮询与显示/原生订阅，晚响应不恢复窗口。`MainWindow.MessageExpansion.cs`只修改角度目标。
- Core、工具审批、恢复封存内核和Mac均未修改。

解耦复查：**通过（本次调用链）**。检查HTTP身份→账本、Protocol→App→显示、原生层级、连接切换/关闭路径和最终diff；网页不能改额度/角色，Engine不读网页/本机提醒状态，UI不写账本，提醒不进入模型/工具/聊天记录。正常供应商与原生桌面窗口仍是必要外部依赖，查询已提供可取消替身入口。

## 验证与候选

网关396项替换供应商回归通过，含26项提醒专项及原HTTP小余额验收：1 Token长上下文/98765输出上限、真实超额结算、耗尽/并发/未知账单/重启、Origin/CSRF/越权/非法数额、持久化与旧响应形状。个人网页36项现有回归通过；真实应用内浏览器1360×900与390×844保存25000、刷新恢复、0关闭均已预览。Chrome扩展连接失败后改用应用内浏览器，未改用户浏览器设置。

实际WPF24项通过，含原生窗口位于Aurora上方、普通窗口覆盖气泡、隐藏/恢复/0关闭、真实预留避免误报、连接切换/关闭晚结果门禁、两种标志整圈采样；原聊天开合、长正文选择/复制/滚动、快速反向、思考/取消及96帧裁剪回归通过。第一次层级测试发现WPF默认TOPMOST，修复后复验通过；首次句柄失败为验收脚本在气泡重建后引用旧HWND，已重新读取当前句柄。

Windows x64自包含完整候选：`artifacts/token-reminder/app/Aurora.exe`。配套Linux x64自包含网关：`artifacts/token-reminder/gateway/`。候选从独立worktree构建，基线只含已提交main与本次新增内容，其他未完成任务源码未混入；正式 `artifacts/app` / `artifacts/exe` 与生产网关未替换。本轮不收费调用真实供应商，实际DeepSeek账单及生产部署待正式更新后验收。证据在 `artifacts/token-reminder/verification/`（生成文件不提交），合并后复验记录见 `main-validation.json`。

## 独立复验

在win目录执行，`<cache>`必须是任务独立绝对目录，`<output>`为独立验收目录：

```powershell
rtk proxy dotnet build tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <cache>/gateway
rtk proxy dotnet <cache>/gateway/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <output>/gateway
rtk proxy dotnet build tests/Aurora.ClientConsoleChecks/Aurora.ClientConsoleChecks.csproj -c Release --artifacts-path <cache>/client
rtk proxy dotnet <cache>/client/bin/Aurora.ClientConsoleChecks/release/Aurora.ClientConsoleChecks.dll --check <output>/client
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release -r win-x64 --self-contained true --artifacts-path <cache>/desktop -o <output>/app
<output>/app/Aurora.exe --token-reminder-smoke <output>/reminder
<output>/app/Aurora.exe --message-smoke <output>/chat
```

验收模式只写给定输出目录内的独立数据，不修改正式账号、账本或桌面配置。保存提醒后的同步最多等待30秒；隐藏为本次运行状态，永久关闭用网页数额0。
