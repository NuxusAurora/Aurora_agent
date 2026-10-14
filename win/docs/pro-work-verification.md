# Aurora-pro工作能力与界面

## 状态与入口

Windows阶段1–3源码已实现，并于2026-10-14随Windows 1.0.8和配套网关发布到111.229.103.70；本机现用1.0.5/PID11088保持，真实安装由用户手动点击「更多功能→更新」完成。生产供应商的完整业务任务仍待安装后实测；专项HTTP回路使用模拟供应商，并实际执行本机工具、生成文件及检查完成条件。

发布源码为`c3b5c46`。主分支复验：Pro/Office 68项、网关462项、Pro WPF、原生工具和更多功能菜单46项通过；菜单真实鼠标回归采用条件等待修正测试时序，不改变生产菜单逻辑。客户端部署回执：`published_version=1.0.8`，备份`/var/backups/aurora-updates/aurora-client-update-1-0-8-c3b5c46`，保留1.0.7/1.0.8。网关部署目录`/opt/aurora-gateway/releases/aurora-gateway-upload-pro-20261014-c3b5c46`，受保护备份同名，health为ok、供应商已配置、既有数据摘要保持。最终客户端包SHA-256及完整上传包摘要保存在`win/artifacts/client-updates/1.0.8-c3b5c46/upload/package.sha256`。

点击Aurora-pro切换六角标志并展开。主窗口和「任务与成果」默认占满桌面可用区（保留任务栏），各自保存用户调整尺寸，已有尺寸优先。Pro可拖左上角调整；Light回到紧凑模式且保留草稿。界面使用Codex参考图的项目侧栏、中央记录、底部多行输入及发送；Enter发送、Shift+Enter换行。鼠标进入项目标题行或键盘聚焦该行时显示更多/新增操作，更多菜单提供当前任务操作；侧栏当前只显示Aurora及当前任务，尚无多项目管理或历史任务切换。

「任务与成果」显示真实阶段和版本文件，可打开、内容预览、另存。另存需原始目标和准确目的路径确认，拒绝不报告成功；不覆盖已有文件。新任务、暂停、继续、取消复用Planner命令，执行中补充复用既有流式插话队列，不丢已完成成果。

「更多功能→个性化」设置昵称和主题色。默认昵称为当前登录名；昵称/颜色按登录名分开保存到`personalization.json`，不写登录名或凭据。API key连接未提供登录名时默认显示「用户」。昵称进入既有人格的称呼数据，Aurora称呼用户时使用当前昵称；它不表示身份或授权，用户本句明确的称呼仍优先。新用户记录保存昵称和用户角色，旧「你」记录显示当前昵称，助手仍显示Aurora。八种基础色为白、蓝、绿、橙、紫、红、青、粉，保存后同步改变两种模式标志及用户气泡；按用户要求，白底深色字，其余气泡白字。恢复默认清除昵称覆盖并回到白色，取消不保存。

## 能力与限制

- Word：可编辑标题、段落、表格、分页；唯一段落文字替换保留其他内容和未修改样式。
- Excel：可编辑单元格、显式公式、表头/冻结行及原生柱状图；生成/修改时重新计算，坏公式阻止成果发布，更新图表缓存。
- PPT：可编辑16:9标题、正文、原生表格及备注；唯一段落修改保留其他幻灯片。每页正文至多7段短文本、表格至多8行5列，不适用于任意复杂模板重排。
- 输入读取：docx/xlsx/pptx及PDF文本层，分页且有输出预算；扫描PDF标记需要OCR，无图片理解/OCR。旧二进制格式、宏和嵌入对象拒绝。
- 内容预览为转义的离线HTML，不代表Office原生版面。结构、公式、验收词检查与版面检查分开，运行时`layout_verified`保持false。开发验收样本已用隔离LibreOffice渲染并逐页查看，不能据此保证任意用户文档的版面。
- 一轮本机任务仍保留既有45分钟操作时限及外部工具审批。文件与内容验收并不证明模型充分理解任意业务需求。

成果生成/修改先写临时文件，重开检查后发布唯一版本；失败或取消不发布半成品。目标由TaskJournal原始用户请求绑定，模型不能同目标自行降低验收要求；用户真实补充后需重新定义和核对，旧版本保留。完成检查要求所有阶段完成、所有必需格式的最新版本已核对且hash未变。中断的办公生成/修改须通过`inspect_operation`核对持久操作ID，返回有已提交成果或无已提交成果；未知导出读回原目的文件，旧调用不重放。

## 源码与复验

`src/Aurora.Work`拥有Office处理/任务成果状态；`src/Aurora.Tools/NativeToolRuntime.cs`拥有路径、审批和执行。`src/ClearDesk.GatewayProtocol/WorkToolCatalog.cs`仅定义契约，网关能力只向Pro提供；`GatewayPlanner.cs`负责现有任务绑定、补充与完成检查。WPF入口为`MainWindow.Work.cs`、`MainWindow.ProLayout.cs`、`MainWindow.ProSize.cs`、`WorkWindow.xaml`及独立尺寸偏好。

在独立缓存目录复建（不使用正式app/exe目录）：

```powershell
rtk dotnet publish win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained true --artifacts-path <缓存>/build -o <缓存>/app
rtk dotnet run --project win/tests/Aurora.WorkChecks --artifacts-path <缓存>/build -- <缓存>/checks
rtk proxy <缓存>/app/Aurora.exe --work-smoke <缓存>/ui
rtk proxy <缓存>/app/Aurora.exe --streaming-steering-smoke <缓存>/steering
```

验收记录保存于`win/artifacts/pro-work/evidence`，隔离候选位于`win/artifacts/pro-work/candidate`；这些是未跟踪的开发产物。

main复验：工作/个性化检查以`checks.json`为准、真实WPF29项、网关462项（模拟供应商）、任务回路99项、本机工具105项通过，更多功能菜单/单文件下载验证通过。启动欢迎也使用当前昵称，首次不覆盖为旧默认称呼。三种真实文件均重新打开，Word/Excel/PPT的开发样本经过渲染目检；Excel修改后的数值、公式及原生图表已核对。证据JSON记录具体检查；个性化截图由实际WPF内容渲染，避免桌面层窗口被前台应用遮挡。

## 解耦复查

通过，范围为本次Work/Tools/Protocol/Gateway/Planner/WPF及直接调用方：Office模块不引用WPF、Core、Protocol或Gateway；Protocol不持有执行器；Tools复用原路径与用户审批，WPF只消费快照和用户命令，快照克隆不能修改持久状态。长生成在状态锁外，发布前再次检查任务/取消；预览窗口由Owner管理，关闭停止计时器并取消导出，旧回调不恢复已关闭窗口。明确模式切换/拖动与普通内容裁剪分开。外部Office库可通过独立模块替换；供应商与系统应用依赖沿用现有适配入口。

保留项：没有运行时原生版面渲染器及多项目/历史任务浏览，尚未做真实供应商完整业务任务验收。未涉及Mac、恢复内核、服务器发布或当前安装客户端。

个性化边界：`PersonalizationPreferences`独立拥有昵称/颜色的原子持久化；连接提交成功后WPF才切换当前登录名，失败保留旧显示。Planner只读取昵称作为人格数据，Core/Protocol不依赖个性化实现；主题只进入WPF资源/消息角色样式。关闭收回对话框，保存前复核窗口、连接及忙碌状态；保存失败不发布偏好。

## Codex当前任务界面对齐（2026-10-14）

本轮先以OpenAI官方Codex应用介绍及官方工作区截图为基准核对功能和视觉，不再凭印象追加入口。Pro侧栏保持单一当前任务，不显示或切换历史任务；当前任务行增加短状态，执行中显示已完成阶段数，完成后显示成果数。点击仍进入原有「任务与成果」，没有新增任务状态所有者或第二套命令路径。

「任务与成果」窗口改用与Pro一致的深色背景、弱边界、圆角行选择和紧凑按钮，保留阶段、成果、预览、打开、另存、新任务、暂停、继续、取消的既有契约。源码入口为`MainWindow.xaml`、`MainWindow.ProLayout.cs`、`WorkWindow.xaml`及`WorkWindowProbe.cs`；未新增历史索引或历史快照API。

独立自包含Release发布成功，`--work-smoke`真实WPF探针30项通过，覆盖当前任务阶段/成果摘要、成果操作、宽窄窗口、Pro尺寸和关闭清理。`pro-chat.png`、`work-results.png`及`work-results-small.png`已逐张目检；任务缓存不作为发布产物。解耦复查通过：`WorkWorkspace`仍单独拥有当前任务与成果状态，WPF只消费克隆快照并通过既有Planner回调发命令，没有新增反向引用、循环依赖、共享可变状态或取消后迟发回调。保留项仍是运行时原生Office版面渲染、命名项目管理、diff审查/行内评论、集成终端、Skills/Automations管理界面及真实供应商完整业务任务验收。
