# 对话上下文与桌面图标修复验证

2026-10-12，America/Los_Angeles。

## 问题与结果

原日志中“隐藏桌面图标”仅写入并读回HideIcons=1，实际Shell视图未隐藏；后续每句话创建新会话且不带历史，导致“没有隐藏啊”“右上角那些”“隐藏”反复被当成独立模糊请求。

修复后，CodexPlanner实例保留有界语义历史，MainWindow通过IPlanner反馈真实执行结果；近期明确的对象适用于后续省略表达。图标显示/隐藏由受约束布尔动作通过Windows适配器执行，成功要求读回实际视图标志。原生审批、模型/CLI选择及进程取消清理保留。

## 功能证据

- 修复前两项回归分别失败：下一句缺少上句请求；Core不支持受约束的图标可见性动作。
- 修复后15项RepairChecks通过：上句/澄清、实际失败结果、实例隔离/清空、工具失败/取消、有界历史、计划不等于执行；布尔动作预检、幂等隐藏、未生效拒绝、部分故障恢复、写后取消恢复、恢复失败说明、写前取消及组件撤销隔离。
- AgentChecks12项通过，包含原生审批、当前CLI选择、工具/组件共存、失败/非法/超量输出、进程树取消和超时清理。Core原有88项通过；合计115项。
- 真实Shell验收通过：`0x40200220 → 0x40201220 → 0x40200220`；仅改变0x1000，重复隐藏幂等，重新显示后25个图标的身份/位置保持。Explorer异步重新枚举时，验收等待枚举完成后比较。
- 真实AI经过MainWindow→CodexPlanner→Controller→WindowsActions连续执行“隐藏桌面图标”→“没有隐藏啊，右上角那些”→“再显示出来”→“隐藏”，计划均为set_icons_visible，执行均成功，实际可见性依次false/false/true/false。最初一次真实联调最后的“隐藏”仍澄清；日志确认历史已传入后收紧省略目标规则，完整四句重新通过。
- 实际控件预览保留360×44深色输入条、系统字体及清楚的层级，成功反馈仍按既有规则进入记录；本次未改视觉结构。真实控件预览与原生图标标志分别验收，不以编译作为桌面像素证明。

依据：[Microsoft FOLDERFLAGS](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-folderflags)定义FWF_NOICONS=0x1000；[GetCurrentFolderFlags](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview2-getcurrentfolderflags)读取实际应用的标志。

持久证据位于 `artifacts/evidence/context-icons/`：真实多轮结果、原生读回、控件预览、交付源摘要和运行包元数据。程序在 `artifacts/context-icons-app/`；正式包以已完成的模型、聊天记录及light/pro界面基线8bf1ef0加本次修复构建，排除仍在开发的聊天展开闪烁改动。验证结果归属于这些构建，不覆盖后续并发改动。

正式更新已完成：通过明确的WPF主窗口发送WM_CLOSE正常关闭14560，替换完整已验证包并重启13696。Aurora.dll和ClearDesk.Core.dll摘要与候选一致，输入窗口及桌面容器均可见且720×88（当前200% DPI），原生挂载关系保持。更新后再次读回实际视图0x40201220，桌面图标保持隐藏。元数据见 `runtime-package.json`；此前运行文件备份在证据目录的 `previous-runtime/`。

## 解耦复查

通过，检查范围为IPlanner及MainWindow请求/关闭路径、CodexPlanner进程与记忆、Core动作预检、WindowsActions分派和图标服务/COM资源生命周期。

- UI通过抽象IPlanner传回结果，规划器不依赖WPF、显示层ObservableCollection或Controller；历史只归每实例，不落入组件持久化或撤销。默认接口方法保持既有替换规划器兼容，关闭释放记忆，失败/取消不记成功。
- 图标动作由Core预检完整计划后交给WindowsActions；Core不引用Win32/Codex。Shell可替换；每次操作拥有并释放视图，只写NoIcons掩码，文件、布局备份和其他标志保持。
- 取消/故障恢复使用原可见性，恢复验证不用已取消令牌；失败恢复不会报告成功。保留既有平台组合依赖，没有新反向调用或全局状态。

历史保留最近12轮且会缩短长内容，当前运行关闭后清空；不是永久记忆。原生读回已在本机验证，其他Windows版本和Explorer重启后的兼容仍受现有平台限制。
