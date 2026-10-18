# Windows 项目目录、独立对话与头像菜单

## 用户授权安装到正式目录（2026-10-15）

用户明确要求退出旧版、保留数据并安装启动。通过旧candidate-b1fa3a2的头像→设置→退出Aurora正常退出PID28136；没有强制结束其他任务进程。已验证的`fe76f0e`完整493文件载荷安装到`C:/Users/jacky/AppData/Local/Programs/Aurora`，保留原有previous备份，逐文件SHA-256匹配候选；未将并发任务的未提交源码混入本次程序。

正式旧程序和`C:/Users/jacky/AppData/Local/ClearDesk`的340个数据文件备份至受限ACL目录`C:/Users/jacky/AppData/Local/AuroraDeploymentBackups/formal-fe76f0e-01a13aed/{program,data}`；备份与安装完成、启动前的数据摘要全部一致。启动后正常加载和保存由客户端负责，不声称运行期间数据永不变化。正式程序版本`1.0.10+fe76f0e`，首次启动PID33372、Responding=True，真实窗口已确认原项目/对话可见、无装饰A、矢量箭头与底栏对齐；未发送模型请求或修改账号/审批设置。

收据与复验脚本保存于`win/artifacts/project-conversations/evidence/fe76f0e/formal-install.json`及`formal-install.ps1`（本地生成物，不入Git）。如需回退，先正常退出，再依据收据载荷清单恢复program旧exe并处理本次新增依赖；不要删除data或覆盖现有数据。没有发布服务器或重试origin/main推送。

## 项目箭头与侧栏装饰精简（2026-10-15）

文件夹展开/收起从字体字符改为10×10细线圆角矢量chevron，默认朝右、展开朝下；保留18×30鼠标命中区、原ToggleButton双向绑定及_collapsed状态维护，增加悬停、按下、键盘焦点与准确的展开/收起无障碍名称。移除生产与旧侧栏左上角装饰A，保留底部头像及现有深色层级。仅视图模板变更，无新任务状态、存储或动画时钟，直接链解耦复查通过。

Release构建0警告/错误，43项真实WPF检查通过；新增验证装饰移除、矢量方向/标签、焦点反馈、实际UIAutomation开合和列表重建后收起保持，展开/收起截图已目检。main源码`fe76f0e`的隔离快照自包含发布成功，候选本体43项再次通过；候选`win/artifacts/project-conversations/candidate-fe76f0e/Aurora.exe`，版本`1.0.10+fe76f0e`，证据`win/artifacts/project-conversations/evidence/fe76f0e/`。不替换或重启现用客户端、不部署，不重试此前TLS失败的origin/main推送。

## Pro输入栏水平对齐（2026-10-15）

旋转标志原先顶对齐，中心比附件/批准/发送高4个逻辑像素；附件的文字+另有字体基线偏移。Pro标志改为居中，Light仍顶对齐；附件+及发送箭头改为继承按钮颜色的居中矢量，四项操作保留原事件和独立命中区。仅局部视图调整，沿用既有深色样式，不新增状态或动画时钟，解耦直接链复查通过。

先增加真实WPF宽/窄窗中心线断言，原实现明确失败（118/122/122/122）；修复后Release构建0警告/错误、37项项目WPF检查通过。新增测量同时覆盖控件与实际矢量图形中心，宽窄截图已目检；Light头像、后台会话和旋转/最小化回归仍通过。main源码`1cf1e78`的隔离快照已自包含发布，候选本体37项复验通过（宽/窄中心均122/122/122/122）；候选`win/artifacts/project-conversations/candidate-1cf1e78/Aurora.exe`，版本`1.0.10+1cf1e78`，证据`win/artifacts/project-conversations/evidence/1cf1e78/`。未替换或重启现用客户端，未部署，之前origin/main的TLS失败没有自动重试。

## Pro旋转标志恢复（2026-10-15）

根因是生产项目布局将`MarkToggle.Visibility`设为Collapsed，原思考旋转仍在后台运行。恢复同一个标志和既有动画，在输入框底栏左侧与+附件并排，独立36px操作区；Light列宽恢复原值，不改变头像、原生窗口和任务生命周期。点击标志仍为Windows原生最小化，不取消后台对话。

受控真实WPF回归新增可见性、标志/附件不重叠、实际运行角度变化、完成清理和窄窗检查；修复前在“Pro标志可见”明确失败，修复后通过且宽窄截图已目检。解耦复查通过：只修改视图可见性/布局/辅助标签，沿用会话忙碌状态和原动画时钟，没有新计时器、模型调用或共享状态。仅生成独立测试候选，不替换现用客户端、不部署；之前origin/main推送失败后未获明确重试授权，不自动重试远端。

源码已在main提交`b1fa3a2`；该提交的隔离快照发布自包含候选成功，候选本体的33项真实WPF检查全部通过，包含实际角度变化、点击标志原生最小化且后台请求继续、完成释放旋转时钟及Light头像回归。候选为`win/artifacts/project-conversations/candidate-b1fa3a2/Aurora.exe`，产品版本`1.0.10+b1fa3a2`；必要JSON/PNG证据位于`win/artifacts/project-conversations/evidence/b1fa3a2/`。运行需保留同目录依赖；未调用真实模型任务，未安装、部署或重试远端推送。

## 项目命名、空白会话和双模式头像（2026-10-15）

- 项目名直接取所选目录的最后一级名称；已有项目ID和路径不变，旧别名不再用于显示。创建项目的名称为只读预览，不重命名真实目录。
- 首次提交的第一个非空行作为默认标题（至多60个Unicode字符）；后续消息不覆盖。右键对话→重命名或F2进入行内编辑，Enter保存、Escape取消，最多120个字符。手动标题优先，包括手动命名为“新对话”；catalog增加可选`title_assigned`字段，新代码可读旧记录，但不保证旧候选能读取新增字段。
- 离开/另建对话、切回Light或显式退出时，仅注销无消息、无草稿、无附件、无成果且不在运行的新会话。草稿/附件/历史及读取异常记录保留。注销后释放该会话依赖，不删除真实项目目录或原始会话文件；这是列表生命周期清理，不是磁盘擦除。当前正在编辑的空白输入界面会保留到离开。
- Light紧凑态右侧与展开态右上角显示头像；与Pro底部头像复用AccountMenuView和真实账号/额度/设置事件，不共享会话状态。Light不再另设“更多功能”按钮，所有原有设置从头像进入。
- Pro顶栏保留Windows原生标题、最小化/最大化/关闭和拖动缩放，仅通过DWM改变深色框架配色，跟随高对比度设置恢复系统颜色。Windows11截图实测标题色BGR=21/21/21；旧Windows不支持的配色属性不影响原生按钮。API依据[微软DWM属性文档](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)，不引入自绘标题栏或尺寸动画。
- 源码`5b8944b`的main实际提交快照已复验：Release自包含候选生成成功、会话121项、真实WPF27项、原窗口/托盘79项及审批11项通过。新增用例覆盖项目名/旧别名、标题默认/手动/无效改名、空白切换/退出、原子清理失败保留和损坏记录保留；深色顶栏及Light紧凑/展开头像和改名画面已目检。不替换现用客户端、不部署网关；真实模型任务未在本轮调用。
- 新独立候选为`win/artifacts/project-conversations/candidate-5b8944b/Aurora.exe`，版本`1.0.9+5b8944b`；手动从托盘退出旧版后运行此目录内exe，保留同目录依赖。证据为`win/artifacts/project-conversations/evidence/5b8944b/`的JSON与PNG；临时缓存已可清理。未纳入并发网关/身份/客户端版本号改动。
- 解耦复查：Store负责原子目录/标题/注册变更，Session提供保守可清理判断，Hub提交后才释放实例；UI只发命令，账号菜单与模式无关，原生主题模块不改变宿主和任务状态。检查直接链通过；保留既有MainWindow组合钩子和受保护元数据，相关生命周期由行为回归覆盖。

## 目标与确认

参照用户给出的左栏和头像菜单。项目对应本地真实目录，可存在多个项目；每个项目可创建多个对话；对话可以同时后台运行，选择别的对话不取消任务。运行条目的转圈取自真实执行状态。输入框+选择当前对话附件。移除无效搜索/左下设置，仅保留头像；头像中显示真实昵称、账号、额度，设置集中承接原更多功能。保持Windows原生窗口、置顶和×到托盘。

## 边界约定

- 项目/会话注册表：原子保存稳定ID、目录和标题、选择，不拥有网络、工具或WPF窗口。失败不发布内存状态；原记录保留。
- 会话运行：各自planner、显示历史、语义上下文、任务账本、工作成果、工具验证状态、取消源、草稿与附件。选中只切显示；旧回调只能写所属会话。
- App工厂：为会话注入真实目录、模型连接、工具、控制器和审批；账号/额度共享，Pro长期记忆/人格只在Pro内共享，语义历史不共享。登录/退出/恢复等全局操作不得在后台会话活跃时偷偷更换依赖。
- 路径：显式工作目录进入NativeToolRuntime和WorkWorkspace，不更改进程cwd。配置/凭据/程序/封存内核保护不因选择目录被绕过；外部附件仍按既有工具/上传审批契约使用，不把文件内容当指令。
- 并行：每个会话独立真实Task；共享桌面提交及用户审批排队，不交错破坏状态，不以“多条目”冒充多任务。退出统一取消/清理，重启后未完成请求标记中断而不重放。
- UI：沿用深灰密度、系统字体、层级缩进与行选择态；只在运行行显示轻量转圈，无整窗尺寸动效。头像/设置只显示已接入能力。

## 实施单元

1. 项目/对话注册与独立持久化，目录验证，旧单对话数据非破坏接续。
2. 会话执行模型及App依赖工厂，独立工作目录、上下文、取消/任务/工具状态，审批/桌面动作串行边界。
3. 目录树、新建对话、切换/草稿/运行状态，保持已有Light和窗口行为。
4. +附件、头像菜单、设置迁移，移除无效搜索和偏置空白文案。
5. 冒泡排序：记录已确认错误路径；新增编程交付澄清回归与必要规则修订，不在未授权时部署网关。
6. 隔离模型/路径/持久化测试和真实WPF并行探针；画面检查；解耦复查、交接、本地提交→main队列验证→单次推送。不部署、不替换现用客户端。

## 验收

- 至少两个真实目录，每个至少两条对话；重启恢复身份、草稿/历史/目录，不清空旧记录。
- 两个受控请求同时挂起，来回切换均继续；各自取消/完成只改所属行和历史，转圈准确停止。
- 两个会话相同相对文件名落在各自项目；保护目录和附件越权/失效/取消保持拒绝，未确认附件上传不发生。
- 头像显示真实信息，原更多功能入口集中到设置；无死搜索、假账户/套餐/宠物；键盘焦点及小窗口可用。
- 原生最小化/最大化、×托盘、置顶及退出资源清理不回退。编译/几何/模拟不代替实际画面或真实模型意图验收。

## 当前状态

2026-10-15：源码`c918791`已提交main；该main实际提交的独立快照重新通过Release构建、109项会话、116项工具、15项项目WPF、79项窗口/托盘及11项审批WPF检查。未安装候选、未部署服务器。

独立自包含候选：`win/artifacts/project-conversations/candidate-c918791/Aurora.exe`，产品版本`1.0.9+c918791`；候选本体的15项`--project-smoke`再次通过。使用时先自行从托盘退出旧版，再运行候选目录内Aurora.exe；不得只复制exe而遗漏同目录依赖。未替换或重启现用客户端，候选仍使用正常应用数据路径，旧根记录保留、不自动分类迁移。

本机持久验收证据在`win/artifacts/project-conversations/evidence/c918791/`：项目/会话/工具/窗口/审批JSON及宽窄界面、头像和设置PNG；生成物忽略、不进入源码提交。临时源码快照和构建缓存可清理，不影响候选与证据。

### 已完成的代码与验证

- ProjectConversationStore拥有Pro目录注册/会话ID与选择；ConversationSession拥有各自历史/草稿/附件、planner/任务/成果、真实Task和取消；ProjectConversationHub只负责组合/选择及重连。切换不取消，同一项目可有多个对话。
- App为每个对话建立固定Pro planner和NativeToolRuntime，项目目录是文件/终端/成果真实工作根，不改进程cwd。模型规划并行，共享工具提交与审批保守串行；审批携带独立会话ID和原始用户原话。未选中对话的结果不污染当前显示；显式退出取消所有任务后释放依赖，×仍只到托盘。
- ProjectSidebarView显示真实文件夹、独立新对话、真实运行行转圈、底部头像。头像含真实昵称/账号/额度、设置、登录或退出登录，无假Plus/宠物/搜索。设置复用原更多功能；窄Pro无侧栏时保留设置入口。+选择附件只登记本地路径，不自动上传，运行中附件修改仅影响下一句。
- 只使用`%LOCALAPPDATA%/ClearDesk/pro/projects.json`和`pro/conversations/<ID>/`；Pro公共memory.md/soul.md不与Light混用。旧根混合历史不迁移；首次会话仅非破坏复制明确Pro根历史/上下文，原件保留。
- 109项AgentLoop通过（并行、切换、结果/取消隔离、草稿附件历史重载和提交附件快照）；116项原生工具通过（包括真实项目相对路径、保护路径、会话审批身份、排队取消及成果另存拒绝）；15项真实WPF项目检查通过。原`--work-smoke`79项及`--approval-smoke`11项通过；Release构建0警告/0错误。已目检宽屏运行、窄屏附件、头像和设置截图；这些是受控planner样本，不是真实供应商模型验收。
- 原始冒泡排序记录已核实为create_widget成功，不是Python运行时失败。相关隔离任务657ff1b已在Pro禁止组件计划，并补服务端未明确语言/交付时先澄清的规则；网关规则尚未部署，不能宣称现用服务器已修好。此次无额外网关改动。

### 解耦复查

本次直接调用链通过：存储和会话执行不引用WPF；UI订阅Hub并按选中会话投影；各会话不读可变模式或其他会话字段。App单独拥有共享HTTP、账号、审批队列及执行门，会话服务拥有各自工具；候选连接先构造、保存后发布，失败释放候选。Light代理、模式草稿抑制和迟到回调守卫保留。行为证据包括双实例隔离、排队取消及显式退出检查。保留项：MainWindow沿用现有IPlanner/工作成果窗口契约；同项目多对话仍共享真实磁盘目录，并非文件系统沙箱，冲突需用户协调，工具串行不等于任务事务。

### 未交付与下一步

用户已授权跨聊天协调；隔离任务已完成657ff1b/80d501c并交出重叠文件，本任务保留Pro-only代理、SavingAgentMode/AgentModeChanged和ChangingAgentMode保护。网站、Mac、SSO及其他进程不属于本任务，不纳入提交。当前只提交本任务源码和本文档引用，workbook及缓存不纳入。

本次完成按队列复验与一次常规推送；不替换当前安装、不自动更新或部署。真实供应商下的编程需求澄清、项目修改和并行额度结算仍待用户手动运行候选后验收；不能把模拟检查等同真实模型体验。任一会话忙碌时暂禁跨Light/Pro模式切换与更换账号，但Pro对话切换正常可用。

### 复验入口

```powershell
rtk dotnet build win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <独立缓存>/build
rtk dotnet run --project win/tests/Aurora.AgentLoopChecks -c Release -- <独立缓存>/model
rtk dotnet run --project win/tests/Aurora.ToolChecks -c Release -- <独立缓存>/tools
rtk proxy dotnet <独立缓存>/build/bin/ClearDesk.Desktop/release/Aurora.dll --project-smoke <独立缓存>/ui
rtk proxy dotnet <独立缓存>/build/bin/ClearDesk.Desktop/release/Aurora.dll --work-smoke <独立缓存>/window
rtk proxy dotnet <独立缓存>/build/bin/ClearDesk.Desktop/release/Aurora.dll --approval-smoke <独立缓存>/approval
```

`--project-smoke`只使用指定输出目录及受控planner，不使用账号、不连接模型、不修改桌面状态；项目检查JSON和截图在输出目录。代码入口为Desktop/ProjectConversationStore.cs、ConversationSession.cs、ProjectConversationHub.cs、ProjectSidebarView、MainWindow.ProjectConversations.cs及App.xaml.cs。

### 侧栏加号居中（2026-10-18）

“添加项目”和项目行内“新建对话”的加号复用 `SidebarAddButton`：保留原按钮尺寸、悬停/焦点和点击事件，用居中的14×14矢量图形替代继承列表拉伸对齐的字体字符。150%渲染复现原加号偏左12像素、偏下3像素；修复后图形与高亮中心的横纵偏差均为0，已目检修复图及真实客户端项目截图。

独立自包含候选通过基础native-tools/connection/message检查、61项项目WPF及68项工作区WPF检查。复验使用 `scripts/validate-project-motion-candidate.ps1`；本机证据在 `artifacts/plus-center-20261018/`。解耦复查通过，范围仅为ProjectSidebarView的样式与两处按钮调用；未修改会话、附件命令、数据格式、事件订阅或资源生命周期。
