# 持久聊天与上下文验证

2026-10-12，America/Los_Angeles。

## 行为与存储

聊天全文和AI近期上下文每次变更自动保存到本机ClearDesk数据目录，重启加载。聊天由ChatHistoryStore保存，不受AI的12轮限制；PlannerConversation保存最近12轮/32768字符和真实执行状态，不从显示集合取数据。UI关闭只清理显示资源，不清空磁盘。每个CLI请求先保存待处理记录，中断后恢复为结果未确认，既不记成功也不自动重放。

独立ConversationFile使用版本1、同目录临时文件、WriteThrough/Flush(true)、File.Replace及一份.bak；损坏/未知版本/无效数据先保留原文件并验证备份。不能恢复或保存时显示诊断，写失败保留此前文件，可再次保存。完整聊天文件上限64MiB，上下文256KiB，超出报告失败。旧版已经关闭且未存盘的历史无法追溯恢复；保存从本版接收的消息开始。

## 验证

- 修复前，重新创建规划器后上句和实际结果消失，重启回归按预期失败。
- 8项持久化检查通过：规划器重建、40条长中文全文、待处理计划中断、损坏/未知版本/空条目备份恢复与原件保留、不可恢复警告、写锁失败与重试、有界上下文和显式清空、实际WPF恢复/滚动/关闭保留。
- 原有15项RepairChecks、12项AgentChecks、88项Core检查通过，合计123项；仍检查图标幂等/取消恢复、实际结果、原生审批及CLI进程树/超时。
- 两个独立真实AI进程：32180通过MainWindow→CodexPlanner→Controller执行“隐藏桌面图标”，保存2条消息后关闭；33216从同一目录恢复2条原话/结果，单独说“再显示出来”得到set_icons_visible enabled=true，实际视图可见性与执行结果成功，关闭后保存4条消息。各自finally恢复操作前可见性，最后图标保持隐藏。
- 同一发布包通过原有完整聊天/长输入/滚动位置/思考/取消/16次原生尺寸批次回归，暴露中间尺寸帧0，草稿保留和资源清理通过。旧探针的current_session_only字段仅指关闭后显示集合释放，不代表磁盘删除；新增关闭持久化断言单独通过。
- 检查真实控件恢复预览，完整中文及先前执行结果可阅读，保留360宽、44紧凑高度、深色层级及系统字体；没有新增视觉结构。重启后记录折叠，展开滚动可查看全文。

证据在`artifacts/evidence/persistent-conversation/`：restart-write/read.json、real-restored-chat.png、restored-chat.png、message-expand.json、source-hashes.json、verification-summary.json和runtime-package.json。

## 交付

最终源快照为已完成基线2f8de9a加本任务，保留上下文/图标、闪烁修复及light/pro切换，排除仍在开发的ChatMotion/网关。验证对应该快照和独立发布`artifacts/persistent-conversation-app/`，后续并发源码未纳入。

正常关闭正式24748，替换已验证完整包并重启31728；Aurora/Core摘要与候选一致，原生输入及容器可见、720×88（当前200% DPI）、父子挂载正确。实际图标标志保持0x40201220，发布未修改桌面图标状态。正式输出已释放，后续部署须纳入本持久化源，不能以旧规划器或MainWindow覆盖。

## 解耦复查

通过。检查范围为App组合、IPlanner诊断、MainWindow请求/初始化/关闭、ChatHistoryStore、PlannerConversation及ConversationFile调用链。

- 存储仅依赖.NET文件/JSON，不引用WPF、Core或CLI；固定文件和版本归存储。完整聊天与有界上下文各有独立记录及文件，不共享可变状态、组件配置或撤销栈。
- UI只从注入的ChatHistoryStore加载/保存显示消息，通过IPlanner反馈结果和获取诊断，不访问规划器内部历史。存储不反向调用UI或Controller；默认诊断保持替换规划器兼容。
- 关闭清理显示/时钟仍沿用既有生命周期，移除自动ResetConversation，显式重置仍可持久清空。同步原子写无后台队列、迟发回调或新增资源；异常路径清理自有临时文件，失败不冒充已保存。
- 受约束桌面动作及Core预检保持；CLI/审批、图标读回和进程取消检查通过。必要保留项：当前存储同步写入，超大聊天接近容量时会增加保存成本；本机单实例避免多进程同时更新相同正式记录。
