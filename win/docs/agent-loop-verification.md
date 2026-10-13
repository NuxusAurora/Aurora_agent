# Windows持续任务与浏览器、视觉操作

用户授权的三个能力已在Windows源码接入：持久任务续跑、Aurora独立浏览器、截图→模型→操作→实际读回。计划与职责约定见[实施计划](plans/aurora-agent-loop.md)。新客户端需要配套的新网关协议；本任务不部署生产服务，不覆盖正在使用的app/exe。

## 行为与入口

- 聊天命令：`任务状态`、`暂停任务`、`继续任务`、`取消任务`；恢复原目标，使用当前状态及能力，重新申请具体操作确认。暂停/超时/关闭保留进度，取消不假定回滚。没有自动重放旧调用。
- `TaskJournal`原子保存原始目标、最多256次工具操作及实测结果、未知操作、验证欠项和执行阶段到`%LOCALAPPDATA%/ClearDesk/tasks/checkpoints.json`，最多保留20个任务。开始操作前保存失败即停止；损坏记录保留且拒绝覆盖。图片Base64、Cookie、登录凭据和供应商续接密文不进入任务文件。
- 默认每次有工具的运行最多45分钟/64轮；HTTP工具历史滚动保持最多6轮的窗口，保留最近一轮尚未发送的图片；较早进度由`task_progress`分段读取。协议原有8轮窗口/4调用/65536字符及每个HTTP请求4张图片限制保留。不是无限运行，也没有后台调度。
- 未确认操作必须先重新观测；未知文件写入必须读取同一文件。不会用模型的成功文字替代读回。组件执行前登记、实际Controller报告后完成；旧请求回执不能完成新任务，澄清和缺少`task_complete=true`的回复保持暂停。
- `BrowserTools`拥有独立WebView2 profile、最多8个可见标签和24个可恢复标签记录。支持导航、DOM观测、短期元素点击/填写/选择、状态验证、按键/滚动、历史、等待、框架切换、截图、明确上传和下载。元素受120秒、文档/连接/状态/遮挡及请求代次保护。模型没有任意JavaScript/CDP入口；固定脚本在isolated world运行。
- 浏览器登录由用户在可见页面手动输入密码。密码值不回读、不自动保存；设备权限/宿主桥接/外部拖放关闭，弹窗默认阻止。上传仍经过本机文件保护和按次确认；单次上传/下载至多20MiB，下载实际完成后返回大小/SHA256，不启动文件。持久Cookie由网站期限与独立profile决定；会话Cookie或服务端会话过期后需要重新登录。
- 恢复标签仅加载保存URL，不重放表单或点击，旧元素身份失效。授权类敏感查询值不保存到标签恢复URL。任务及浏览器记录不读取聊天集合或恢复内核日志。
- `VisualDesktopTools`在Aurora自己的隔离进程执行。`observe_window`给出实际PNG、原尺寸及短期单次frame；`view_image`单独确认上传，收到下一次模型响应后才允许按画面输入。坐标统一为0..1000；动作前重验进程/句柄、窗口范围、前台及目标附近像素，目标被遮挡/变化时拒绝。
- 可点击、Unicode输入、限定按键、滚轮和窗口内拖动；密码控件及用户仍按键/拖动时拒绝叠加输入。修改后需要`verify_window`实际UIA文本或重新截图/上传/下一模型回合/`verify_visual`。操作前截图不能作为操作后证据。父进程与工具进程确认输入租约，终止后释放属于该请求的鼠标/按键，取消无迟到输入。

## 实际验证

- AgentLoop：30项，超过8轮、滚动窗口、持久暂停、未知操作、同文件读回、重复调用拒绝、保存失败阻断、损坏保留、任务完成反馈、旧回执拒绝、图片回合与前后证据保护。
- 独立写入/读取进程：1项，重启后的pending转为未知结果，不重放。
- 真实WebView2/Windows窗口：35项，动态DOM、中文文本、勾选状态、上传、真实下载/hash、iframe、Cookie、历史/多标签/恢复、取消、真实PNG→JPEG数据、窗口Unicode输入、键盘/鼠标、拖动/滚轮以及读回。使用自有页面/窗口、合成Cookie、替代审批和模拟模型收到图片的回合；没有将其称为真实供应商决策验收。
- Core137、Tools55、Gateway316（替换供应商）通过；旧原生工具27项通过。独立Release构建0警告/0错误。现有网关测试覆盖旧严格客户端、失败/拒绝、账号、额度、计量及真实HTTP回路。
- 已查看实际浏览器窗口/内容和Windows窗口截图。浏览器采用原有系统字体、克制深色地址栏、内容优先、最小加载/错误状态；仅显示地址/状态，未增加介绍或解释性文案。按app-component设计系统复查，无渐变营销卡片、无无关动效。本机200% DPI；其他DPI/多显示器未作为本次视觉验收。

证据与独立候选保存在`artifacts/agent-loop/`：`app/`完整Windows包、`exe/Aurora.exe`自包含单文件、`gateway/`Linux x64网关包，`evidence/`检查/PNG/逐文件SHA256清单。三类发布成功；完整包与单文件各35项真实交互通过，隔离源码的专项30项/跨进程恢复及Gateway316项通过。候选源码树为`31982b92ab4b31d960ec8912621b9d173c7fe06f`，仅含已提交基线及本任务差异，排除其他活动任务源码。生成产物不提交Git。临时验收仅写任务缓存；没有修改正式组件、壁纸、账号或聊天。

## 解耦复查

通过，范围为TaskJournal/GatewayPlanner/IPlanner反馈、Protocol目录/能力/Engine、NativeToolRuntime证据、BrowserTools和隔离Windows输入的直接调用链。逐项检查最终差异、调用方和取消/销毁路径；没有新增Core对WPF/Win32/HTTP依赖，没有读取UI聊天或恢复日志，没有改变封存内核/密码契约。App注入并拥有浏览器，Tools只持有适配契约；Protocol不执行系统操作。请求退出清理观测和证据，浏览器profile/任务保留；窗口与进程分别由自己的宿主销毁。功能通过与此结论分别记录。

保留：浏览器依赖Edge WebView2 Runtime及网站行为；跨进程/跨源复杂iframe、验证码、网站反自动化和任意第三方软件不由自有fixture推断。OS拒绝前台激活或UIPI输入时失败并保留任务，不提权或猜替代目标。终端仍是普通用户权限，进程树/输入租约不等于OS沙箱。

## 生产与真实模型

本次只读查询现用隧道`/health`为`status=ok`、`provider_configured=true`，未输出密钥或凭据。新task/browser/visual协议未由本任务部署到生产；真实模型完整决策及第三方网站/软件任务待在匹配网关版本上验收。候选与生成网关包可用于下一次明确授权的部署；不能只替换Aurora.dll或声称当前生产入口已启用新能力。

## 复现

从`win/`运行，使用新的独立输出目录：

```powershell
rtk proxy dotnet run --project tests/Aurora.AgentLoopChecks -c Release --artifacts-path <build> -- <checks>
rtk proxy dotnet run --project tests/Aurora.AgentLoopChecks -c Release --artifacts-path <build> -- --restart-write <restart>
rtk proxy dotnet run --project tests/Aurora.AgentLoopChecks -c Release --artifacts-path <build> -- --restart-read <restart>
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release --artifacts-path <build> -- <gateway-checks>
rtk proxy artifacts/agent-loop/app/Aurora.exe --agent-interaction-smoke <interaction>
```

`--restart-write`与`--restart-read`必须使用同一新的restart目录并先后运行不同进程；其他检查不可复用旧数据。交互模式只启动自有窗口/回环页面，临时移动鼠标并在finally恢复位置，结束销毁自己的进程和窗口。
