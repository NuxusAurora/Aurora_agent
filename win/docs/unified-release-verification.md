# Windows正式版统一发布验证

2026-10-13，用户明确授权生产网关和本机正式客户端更新。持续任务、独立浏览器、截图操作、账号密码恢复、API key创建/撤销及账号/key双登录均已正式接入。当前账号经用户重新登录后，DPAPI会话线上认证通过且有实际可用额度。

## 当前交付

- Windows完整包：`artifacts/app/Aurora.exe`；单文件：`artifacts/exe/Aurora.exe`。最后正常关闭PID37644，重新启动PID19964；跨命令会话确认存活、原生WPF主窗口可见，父容器为DesktopHost→Progman。完整包和单文件与候选逐文件摘要一致。
- Linux网关：`/opt/aurora-gateway/releases/aurora-gateway-upload-unified-20261013-ee8586f`，current指向此目录；服务active，health为ok/provider_configured=true，仅监听127.0.0.1:5284；沿用SSH隧道，未修改80/443或Mac。
- 统一源码基线：`ee8586f`。客户端另合入本任务RecoveryWindow.xaml/.cs的简短文案修正；密码门禁、恢复内核及回放流程未改。构建来自独立Git归档，后续并发的问候/文字选择、打字、启动动效、任务跟进和选择恢复源码未混入本次成品。验证不代表这些后续源码已发布。
- 候选与证据：`artifacts/unified-release-20261013/`。source.json、source.zip及最终源文件/包摘要明确对应实际产物，发布输出和测试数据不提交Git。

## 使用

展开Aurora聊天，顶部「登录」可选「登录账号」或「使用 API key」。个人网页 `http://127.0.0.1:5284/client/#keys` 支持创建、一次显示/复制和撤销自己的key。key直接连接所属账号同一额度，无需网页登录；普通退出不撤销key，key模式断开只清本机配置。新注册仍为0 Token，由管理员调整实际上限。

持续任务命令：`任务状态`、`暂停任务`、`继续任务`、`取消任务`。检查点保存于ClearDesk/tasks，最多64轮/45分钟，不自动重放未知操作。网页在Aurora独立WebView2 profile中操作，密码手动输入；截图由本机实际像素上传、下一模型回合理解后输入，并取得操作后的实际验证。网络、桌面和外部文件仍按次确认。

恢复入口为顶部「恢复」、标志右键或「恢复全部」。需要当前账号会话和该账号密码在线复验；API key不能替代恢复密码验证，应先切回账号登录。界面已删除介绍/规则说明，只保留标题、计数、密码字段、操作、简短状态和逐项结果。统一恢复不保证撤销任意终端、网页、外部软件或未知操作；既有冲突保留规则继续有效。

## 实际验证

| 检查 | 结果 |
|---|---|
| Core / Native tools / Gateway组合 | 137 / 55 / 354项通过；网关含38项key专项，替换供应商 |
| 恢复与账号 / 持续任务 / 控制台 | 77 / 30 / 36项通过 |
| 独立进程检查点写入→重新读取 | 通过，pending不重放 |
| 完整包及单文件的实际WebView2/窗口交互 | 各35项通过，含DOM、iframe、Cookie、上传下载/hash、截图、Unicode输入、点击/键盘/拖动/滚轮、取消与读回 |
| 两包的WPF双登录 / 恢复 / 原生工具 | 各33 / 15 / 27项通过；恢复简短文案发布后各15项再次通过 |
| 两包的任务栏避让 | 原生探针通过；具体断言在taskbar-checks.json |
| 图表与来源/CSV | 8项图表和11项来源断言通过，Node runner 9个子测试通过 |
| Windows完整包、x64自包含单文件、Linux x64自包含网关 | 发布通过，0编译警告/错误，恢复封存校验正常 |
| 线上API key创建、掩码列表、无Cookie直接认证、共享真实额度、浏览器/S256回传、正确/错误恢复密码、key禁止恢复、key撤销 | 通过，使用隔离临时账号 |
| 真实供应商独立浏览器闭环 | 完成6个工具操作：打开自有页面→填字→重新观察→点击→browser_verify读回→关闭；持久状态为已完成 |
| 真实供应商截图闭环（API key） | 实际observe/view_image→坐标输入/点击→verify_window，真实文件效果为LIVE_SCREEN_OK；最终该链路账本扣额98387 Token，预留0 |
| 当前正式账号与进程 | 用户本人重新登录后DPAPI凭据认证通过、有可用额度；最终PID19964可见且挂载桌面 |

实际检查了登录选择、key字段、浏览器窗口、截图操作窗口和恢复密码/失败/结果PNG。系统字体、清楚字段层级、原生密码框/按钮、必要空/错误/取消状态保持；按ios-hig-design/widgetkit适用原则及avoid-ai-design的app-component检测复查，没有改技术栈或加入介绍性文案。恢复窗口只显示必要状态。多屏/其他DPI、任意第三方网站/验证码与所有软件兼容性不由自有fixture推断。

首次测试把可写账本放在仓库产物目录，Windows两次原子替换出现临时AccessDenied；同一源码移到任务缓存后全套通过，环境占用的具体来源未确定，没有改账号/账本逻辑。首次真实截图流程被200000测试额度预留拦截；增大隔离测试额度后曾因验收工具白名单遗漏list_windows停止，补充仅返回自有窗口的只读观测。另一次HTTP503未形成操作，原因未确定；后续完整截图输入/验证成功，不以失败回执声称成功。计量历史未删除或重置。

四个临时生产测试账号均已停用，所有对应额度和key已撤销；保留实际结算记录。测试使用了真实供应商，成功用量与未知结果的保守扣额分别保留；不代表供应商余额。初次本机旧会话401被明确保留，用户重新登录后再次线上认证成功，没有重置用户密码或绕过认证。

## 数据、回退与维护

服务器切换前停服务，保护备份为 `/var/backups/aurora-gateway/aurora-gateway-upload-unified-20261013-ee8586f`（root/0700）；原accounts/tokens/provider等文件切换前后摘要完全一致。新api-keys.json为服务账户/0600。旧发布 `/opt/aurora-gateway/releases/aurora-gateway-desktop-create-20261013-max` 保留。

本机原包在 `artifacts/backups/unified-20261013-ee8586f/`，简短恢复文案替换前包在 `artifacts/backups/unified-20261013-ui/`。个人配置保护备份在 `%LOCALAPPDATA%/AuroraDeploymentBackups/` 对应两目录，仅当前用户和SYSTEM可读写；部署自身未修改原账号/聊天/桌面/偏好字节，之后gateway.json仅因用户主动重新登录更新。

`scripts/server/deploy-release.sh <绝对上传目录>`校验完整包清单、受保护备份、切换/健康/原数据摘要；切换阶段失败正常回到旧链接并恢复该阶段快照。服务已处理新请求之后，不应直接覆盖回旧账本，须评估新额度/用量/key记录与旧版本格式兼容性。`scripts/deploy-client.ps1 -CandidateDirectory <Windows artifacts中的候选> -ReleaseId <唯一ID>`正常关闭已确认的WPF主窗口、保护数据备份、完整替换、逐文件校验；失败移开部分包并保留原包，无强杀或递归删除正式目录。

## 解耦复查

通过（本次发布组合和脚本边界），必要平台依赖保留。实际追踪App→GatewayPlanner/TaskJournal→Protocol→Engine和NativeToolRuntime→BrowserTools/隔离输入，以及GatewayCredentials→AccountStore/ApiKeyStore→可信LedgerAccess→唯一账本；UI不读写密码/额度内部状态，Core不引入WPF/HTTP。恢复仍先密码复验后回放，封存内核未由本任务改变。实际审查请求/窗口/HTTP/浏览器/输入租约及取消、晚结果和关闭清理；部署工具只负责包/备份/进程与服务，不参与业务认证。恢复文案仅改变显示字符串。功能检查结果与此结构结论分开记录。
