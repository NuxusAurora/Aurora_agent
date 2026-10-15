# Windows 显示与桌面契约

仅阅读本次涉及的小节。此处承接原 AGENTS 中仍有效的实现约束；运行证据以对应主题文档为准，不把历史验证当作本次验证。

## 组件、模板与底栏
- Core 拥有组件状态、受约束模板、纯布局和模板动作；DesktopLookService 拥有固定 look.json、个人模板与底栏事务。外部纯扩展后的模板经 Controller 完整预检；保存接收明确快照，不反向调用 Controller。
- DockHost 拥有窗口与取消源；WidgetWindow 拥有时钟定时器，关闭释放。UI 通过命令改状态。
- 底栏可点击打开、拖入固定/排序/拖出移除，无背景和名称；不移动或删除桌面文件。入口允许显式拖入、限定系统身份及经确认的近期软件，路径仅本机，模型只收 ID/名称；近期候选请求结束清理。
- DockWindow 发出意图，DockInteractions 经外观服务更新；透明颜色键只用于底栏，不改变主入口/组件合成。
- [模板](../../win/docs/mac-templates-verification.md)、[底栏交互](../../win/docs/dock-interaction-verification.md)、[整理](../../win/docs/desktop-organization-verification.md)、[自编组件](../../win/docs/desktop-create-verification.md)。

## 聊天、持久化与可见范围
- 默认 360×52 深色短条、36高输入行、单输入框，无标题/示例/成功回执；必要澄清/错误在输入时让位，全文可在记录中查看。标志始终可点击，历史在输入上方开合；展开可编辑多行，提交/取消恢复单行但保留用户选定的展开状态。
- Light 与 Pro 均为普通顶层任务栏窗口，模式切换不再改变父窗口。更多功能的“窗口置顶”控制并保存同一窗口的 Topmost，两种模式共享；原生×/Alt+F4隐藏到系统托盘，不改模式/尺寸、不取消后台请求；双击托盘或“显示 Aurora”恢复同一窗口，明确退出仍退出应用。普通 Agent 窗口不参与桌面底栏占位。
- Pro 使用 Windows 原生标题栏、最小化/最大化/关闭和可拖拽缩放边框，按实际客户区布局，不裁剪系统边框；打开/返回不播放窗口尺寸动画，不创建覆盖帧或等待渲染接力。Pro 标志点击旋转一圈，不改变窗口或聊天状态，切换途中不叠加点击旋转；最小化使用原生标题栏，Light 标志仍展开聊天。原生缩放结束才保存 Pro 尺寸，最大化/还原即时适配客户区。
- MainWindow.ChatHistory 只管显示/滚动；ChatHistoryStore 每条保存真实原话/回复/执行结果全文并启动恢复，不作为规划上下文或组件配置。滚动旧记录时新消息不抢位置。
- Light 原生窗口初始化一次分配至多 440 逻辑高度，宽度/下沿固定且限制于屏幕；MainWindow 拥有 PresentedHeight/ChatSurface，App 注入 DesktopLayer.Reveal 只更新圆角区域。Pro 原生标题栏不套用 Light 裁剪，普通顶层窗口使用默认渲染模式；仅桌面组件使用软件合成。普通组件/底栏 Place 路径不变。
- ChatMotion 260ms 过渡，反向从当前高度衔接；收起完成才隐藏记录，过程中禁用记录命中。每帧只改 WPF 内容/裁剪，不缩放 HWND 或 WM_SETREDRAW。计时器/回调完成、异常、关闭清理；减少动画直接完成。原生区域成功后归 Windows，失败释放。
- PlannerConversation、显示历史、UserMemoryStore 分开；完整活动对话、新对话原子归档按记忆库当前规则。关闭不能 ResetConversation 删上下文；未完成请求标为结果未确认，不重放，未执行计划不记成功，旧请求结果不覆盖新请求，历史不覆盖审批规则。
- ConversationFile 使用版本格式、同目录临时文件 flush/原子替换及备份；损坏原文件保留并验证备份，保存失败明确诊断。新规划适配器也须接入持久上下文。
- [聊天记录](../../win/docs/chat-history-verification.md)、[开合动画](../../win/docs/chat-expansion-motion-verification.md)、[重绘/可见范围](../../win/docs/chat-redraw-visibility-verification.md)、[记忆库](../../win/docs/memory-library-verification.md)。早期聊天文档中的上下文上限已失效。

## 品牌标志与档位动画
- 中心六边形固定，light 三个角块、pro 六边太阳；围绕各自中心缩放留缝。请求时钟共享、对称回位，全部图形结束恢复/清理；旧回调不得恢复已结束动画。
- MainWindow.AgentVariant 管显示/禁用，AgentVariantPreferences 独立保存 agent-variant.txt；App 注入，请求开始快照，Core/布局不读偏好。先保存成功再显示，请求中禁用切换。输入行 28 高、纵向 padding 1，保持短条并防裁切。
- 独立 800ms 切换 ClockGroup，先转、180ms 后额外角块依次淡入/缩放，反向从当前值衔接；思考开始清理切换。开合保留切换，切换不叠加点击/中心提示旋转；关闭清理所有时钟且回调有代次保护，减少动画直接最终状态。
- [档位](../../win/docs/agent-variant-verification.md)、[切换动画](../../win/docs/variant-motion-verification.md)、[当前模型路由](../../win/docs/desktop-create-verification.md)。旧档位文档中的 Codex 回退已失效。

## 桌面图标与歌词
- Core 仅做图标网格/动作预检；Windows 适配器拥有图标身份、Shell 标志和固定路径备份/恢复，不写组件状态或撤销栈。模型只收白名单方向/间距/可见性摘要，不收实际图标身份、名称或坐标。
- set_icons_visible 必须显式 enabled，经 WindowsActions→DesktopIconService→ShellDesktopIcons 只改 FWF_NOICONS 并读回。不以 HideIcons 注册表为成功证据，不重启 Explorer、不移动文件、不覆盖排列备份；取消/验证失败恢复原可见性，恢复失败报告。
- 歌词源由独立适配器提供，不伪造实时歌词；无歌隐藏、有歌恢复已存配置、暂停保留，缺歌词源提示导入。窗口创建和音乐接入分别验收。
- [桌面图标](../../win/docs/desktop-icons-verification.md)、[上下文与图标](../../win/docs/context-icons-verification.md)（其中旧上下文限制不生效）。
