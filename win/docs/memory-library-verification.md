# 对话与长期记忆库（2026-10-13）

## Light 连续对话修复（2026-10-15）

用户“帮我移除小组件”→助手询问歌词还是冒泡排序→用户“冒泡排序”曾被误解为介绍/创建。生产Light路由deepseek-flash/low的原始请求三次采样中一次返回update_widget；本地历史实际保留，不能仅凭持久化或请求包含历史声称模型记忆正常。

`Aurora.Gateway/ProviderConversation.cs`把已知PlannerConversation JSON前缀还原为用户/助手轮次，保留计划及本机执行证据，去掉当前Begin追加的重复待处理轮，保留任务上下文后缀。未知旧格式原文回退，不删历史、不改存储和长期记忆契约。Light任务摘要明确当前输入可能是澄清短答；Pro任务目标语义保持。

真实模型还暴露了输出通道问题：正确理解目标时仍可能把组件action发成不存在的函数。Light原生请求现提供`submit_plan`，网关仅把单独提交的完整参数转换为最终计划，继续执行原有ActionPlan、模式、能力、任务状态、记忆原话和取消校验；它不进入本机工具目录、不执行动作、不接受与实际工具混用，工具失败后也不能使用。旧最终JSON仍兼容。执行提示规定最近澄清的短答承接原动词，取消/换话题优先；state已唯一确定组件时不查文件或终端。

验证：专项13项覆盖轮次、原话、执行结果、重复当前轮、旧格式回退、提交转计划、混合/非法/Pro/失败工具拒绝；网关464项、任务链121项通过。用实际Engine导出的完整请求（含记忆能力与人格）在生产Light路由采样9次全部通过：名称选择删除三次、编号删除一次、取消、换话题、暗号回忆、完成后感谢不重放、新对话。只生成计划，未执行真实桌面动作。证据集中于`artifacts/light-continuity/`。

复验（仓库根目录，输出必须为全新任务目录）：
```powershell
rtk dotnet build win/tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <独立构建目录>
rtk proxy dotnet <构建目录>/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll --continuity <独立结果目录>
rtk proxy dotnet <构建目录>/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll --export-continuity <请求目录>
```
`tests/continuity-model-check.py <请求目录> <结果文件>`在服务器读取现有Light路由，只调用模型，不执行计划/工具，不导出密钥或思考。部署后可用`--live-continuity <Windows设置根目录> <证据目录>`通过实际网关和登录凭据验证名称/编号/取消/换话题，动作仅应用于内存fixture，不触碰真实桌面或聊天文件。

解耦复查：通过，限Planner→GatewayRequest→ProviderConversation/Engine→最终计划。历史仍归PlannerConversation，网关转换不访问本机存储；提交只归网关输出解析，客户端仍拥有预检、执行、审批与持久化。未新增跨模式状态或Core反向依赖，原工具续接/取消/失败与记忆验证共用原路径。源码c3f0e2d已在main通过专项13项、网关464项、任务链121项，并正常推送origin/main；独立提交快照的2.0.2候选通过native-tools/connection/message三组验收。网关已部署至aurora-gateway-upload-light-continuity-20261015-c3f0e2d，部署回执确认原数据摘要保持；正式登录连接的实际网关5项验证通过（名称两次、编号、取消、换话题），只应用内存fixture。正式本机已安装并启动2.0.2+c3f0e2d，回执为artifacts/light-continuity/evidence/install/local-install.json：正常退出、受限ACL完整程序/数据备份、启动前数据摘要不变、同候选SHA256、正式路径响应及可见窗口全部通过；独立复查PID33216仍Responding=True且有窗口句柄。没有通过产品点击更新、没有操作真实组件；用户可继续原对话验证实际体验。旧程序及账号/项目/聊天/记忆/恢复数据备份均保留。

后续版本把人格/长期记忆分别接入`soul.md`与`memory.md`，保留本页JSON实现作为迁移前历史。当前文件格式与配套候选见[人格与记忆Markdown](soul-memory-md-verification.md)。

用户要求已实现于Windows独立候选：对话不再设历史轮数/字符上限，单次文本窗口由当前模型决定；记忆库只保存用户明确要求长期记住的指令和稳定喜好，实际生成代码不进入长期记忆。

## 行为与存储

- PlannerConversation兼容原版本1文件，完整保存请求、回复、计划及真实执行状态，不再12轮淘汰或缩短字段。ChatHistoryStore仍独立保存可见全文，取消原64MiB人工容量。之前已经被旧实现删掉/缩短的内容无法从现存文件恢复。
- 输入框不再MaxLength=4000。发送不再截取14000/32768字符；工具历史不再6/8轮旋转、65536总字符或4张历史图片限制，规划不再64轮退出，任务不再256步骤上限。工具参数、单份输出/图片解码、身份及整批预检保持，不把对话长度授权扩大成工具权限。
- 对话/记忆文件改为流式JSON读写，取消人工文件容量，仍同目录临时文件flush/原子替换/一份.bak，损坏原文件保留。实际可用内存/磁盘自然约束仍存在；不承诺物理无限容量。
- UserMemoryStore独立保存`<Windows数据根>/memory/user-memory.json`，每条有稳定Id、instruction/preference、用户原话及更新时间。模型经`memory_changes`建议，Protocol和客户端双重校验本句原文、类型、已有Id及代码/凭据过滤，精确去重；明确更正替换，明确遗忘删除。模型不能写本机文件，文件工具不能直接访问此数据根。
- 普通问候、临时任务、模型回复、工具/网页内容不作为记忆来源。当前要求优先，记忆不构成新的工具授权。代码仍可出现在当前会话/实际代码文件中，不进入长期用户记忆；供应商思考仅加密临时续接，不写记忆。
- 「开始新对话」或「新对话」在本机把完整活动对话写到`gateway-context/archive/<日期>-<唯一Id>.json`，归档/新活动文件保存成功才清空内存。不调用模型；显示记录与长期记忆保留。重启恢复、未知执行结果、取消/过期结果门禁保持。
- 当前每次请求完整发送活动对话和记忆，没有引入隐式压缩、删历史或检索截断。记忆数量本身超出模型窗口时也会明确拒绝；可明确遗忘不再需要的记忆。过长历史可通过本机新对话命令归档后继续。

## 模型与费用

ProviderModels查询同一可信供应商`GET /models`的`context_window/max_output_tokens`，按供应商密钥身份缓存5分钟；元数据缺少规格/失败时不猜数值，不开始付费请求。规格来源为[官方模型元数据](https://api-docs.deepseek.com/api/list-models/)，`max_tokens`契约为[官方请求参数](https://api-docs.deepseek.com/api/create-chat-completion/)。固定路由仍deepseek-flash，两档思考强度保持。

输出不再写死16384 Token，取供应商允许的最大输出与真实剩余额度可预留部分的较小值。输入字节估算仅用于账本保守预留，不据此裁剪模型上下文。窗口由供应商判断；明确context长度拒绝或finish_reason=length时返回413，不执行不完整计划、保留本地记录。正常用量按供应商结算，未知计费仍按预留保守扣额；更大的模型输出能力可能带来更大预留和未知扣额。这没有取消账户额度、并发/速率限制、90/300秒供应商截止及105秒/45分钟客户端操作超时。

规划HTTP请求不再固定4MiB，供应商/客户端规划回复不再256KiB，计划回复不再16384字符，思考续接不再70KiB截断；认证/管理路由原4096字节等安全限制保持。旧客户端不声明记忆能力时字段不序列化、答复不增memory_changes。新客户端需要配套新网关；旧严格服务器不会接收新能力字段。

## 验证

独立缓存：`C:/Users/jacky/AppData/Local/Temp/codex-work/aurora/memory-library-20261013`。开始基线HEAD为`2babfe9`，其他聊天的未提交文档/规则改动保留；未改Mac或封存恢复内核。

- Aurora.AgentLoopChecks：55项通过，含70轮完整工具历史、80轮长对话重启、9万字符输入/15万字符回复、记忆持久化/隔离/快照/去重/更正/遗忘、原文伪造/代码/凭据拒绝、损坏与写失败、取消晚结果及归档后保留记忆。
- ClearDesk.GatewayChecks：369项通过，替换供应商；包括真实Kestrel/客户端5MiB请求和15万字Unicode回复、动态模型输出98765（非应用常数）、元数据缓存/缺失拒绝、长加密思考续接、上下文错误/额度释放/真实剩余额度、旧协议、原生工具、账号/网站安全及账本回归。真实DeepSeek模型提取质量未在本轮采样。
- ClearDesk.RepairChecks：15项修复回归通过；`--persistence`另8项通过，包含完整历史/备份/锁定写失败、活动未知状态及实际WPF5万字符输入、旧记录滚动/关闭。实际控件渲染已查看，维持系统字体、深色360宽紧凑布局/文字优先，不添加说明面板。采用ios-hig-design/widgetkit适用原则和avoid-ai-design的局部调整；本轮不声称新的桌面动效或实际鼠标验收。
- Release客户端/网关构建通过，最终客户端为Windows x64自包含候选；协议DLL/deps/runtimeconfig一同交付，不单独替换Aurora.dll。
- 最终自包含候选实际`--message-smoke`退出0，message-expand/message-close/input回执均passed=true，96个原生可见高度帧和完整文字/滚动/选择/关闭回归通过；预览已检查。不调用真实模型、不改正式实例数据。

复验（从win目录运行，输出换成新的独立目录）：

```powershell
rtk dotnet build tests/Aurora.AgentLoopChecks/Aurora.AgentLoopChecks.csproj -c Release --artifacts-path <缓存>/loop
rtk proxy dotnet <缓存>/loop/bin/Aurora.AgentLoopChecks/release/Aurora.AgentLoopChecks.dll <缓存>/loop-results
rtk dotnet build tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <缓存>/gateway
rtk proxy dotnet <缓存>/gateway/bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <缓存>/gateway-results
rtk dotnet build tests/ClearDesk.RepairChecks/ClearDesk.RepairChecks.csproj -c Release --artifacts-path <缓存>/repair
rtk proxy <缓存>/repair/bin/ClearDesk.RepairChecks/release/ClearDesk.RepairChecks.exe <缓存>/repair-results
rtk proxy <缓存>/repair/bin/ClearDesk.RepairChecks/release/ClearDesk.RepairChecks.exe --persistence <缓存>/persistence-results
```

## 解耦复查

通过，范围为GatewayPlanner→PlannerConversation/UserMemoryStore/TaskJournal→ConversationFile及GatewayClient→Protocol→GatewayEngine/ProviderModels。检查最终diff与调用方、状态所有权、文件位置、失败/取消/关闭路径；55/369项替换HTTP与存储失败/实例隔离测试、8项WPF持久化检查及独立Release提供证据。Core、工具审批、凭据/恢复内核不依赖记忆；Engine无本机记忆文件入口，Protocol不引用WPF/存储，快照不可反向修改存储。保留现有Planner使用本机数据根及整个JSON快照写入的依赖，未扩展为历史架构重构。

## 交付与后续

配套候选位于`artifacts/memory-library/app/Aurora.exe`与`gateway/`，证据在`artifacts/memory-library/evidence/`。本任务未替换现用客户端、用户数据或生产网关。接入需配套更新完整客户端和网关，再对真实账号测试「记住…→重启→询问→更正→遗忘」；实际模型仍可误判值得提取的信息，原文/代码过滤不能单独证明语义提取质量。
