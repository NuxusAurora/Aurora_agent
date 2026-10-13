# 桌面图标整理验证

日期：2026-10-12。本机 Windows 11、3200×2000 主屏、200% 缩放，25 个可见桌面图标。实施约定见 [图标整理计划](plans/desktop-icons-v01.md)，命令和当前范围见 [运行说明](../RUNBOOK.md#图标排列)。

## 功能与证据

- Core 51 项通过，包括网格均匀间距、左右、负坐标、边界、组件避让、溢出拒绝、非法方向/间距及整组预检阻止副作用。图标动作是平台外部动作，不改组件配置、revision 或撤销栈。
- 替换 Shell 检查通过：原子备份、重新构建服务后从磁盘恢复、部分定位故障回滚、定位后取消回滚、已有备份保留、无空间不写、备份失败不移动、新增/删除身份处理及视图释放。设置摘要损坏会返回缺省值，不阻断其他 AI 操作。
- 原生验收实际将 25 个图标按右侧正常、左侧紧凑排布，逐项读回位置，保持身份和数量不变，随后恢复全部原坐标和 Shell 标志。结果见 icons-smoke.json、before/right/left.json；不是根据计算值推断成功。
- 真实 AI 第一次通过实际 RunRequestAsync 对话入口理解“把桌面图标排到右侧，间距紧凑一些”，生成 arrange_icons/right/compact，并成功定位。加入设置摘要后再次理解“把图标再排紧凑一点，方向保持之前的”，生成 arrange_icons/left/compact，保留此前左侧方向。两次都验证真实 Shell 位置与恢复；后者见 icons-ai-smoke.json 和 adjusted.json。
- 每次验收用独立配置；原始恢复快照额外保存在 original-recovery.json，测试结束恢复最初桌面排列。生产备份仍采用固定的用户数据路径；只在用户指令时整理。
- Release 构建 0 警告 0 错误；发布版的静态预览、无曲收起回归和请求中关闭清理均通过，证据保存在 artifacts/evidence/desktop-icons/。已查看实际 WPF 入口预览，系统字体、单一输入框和简短示例无文字重叠；网格按系统实际间距留白，当前组件外扩留出间隔。完整 Explorer 桌面没有被预览接口列为可选窗口，因此由用户实际 Win+D 并通过清桌输入整理指令，确认「排好了，输入框也清楚」。该反馈是桌面排列与入口清晰的视觉证据；不以坐标或 WPF 离屏预览代替它。

## 本机兼容适配

Windows 桌面提供 IShellView，但对 IOleWindow 的单独 QueryInterface 返回 E_NOINTERFACE；使用 IShellView 的继承 GetWindow 前缀读取实际视图 HWND，通过只读探针核对原点与 DPI。

本机 GetFolderViewOptions 返回 FVO_VISTALAYOUT，设置 FVO_CUSTOMPOSITION 返回 E_NOTIMPL。只对已提供 Vista 布局且该可选 setter 明确未实现的情况保留原选项，并读回确认没有变化；其余 HRESULT 不忽略。定位所需的文件夹标志仍须成功并读回一致，每个实际图标位置仍须完全匹配；不能写入或读回时回滚并报告失败。Microsoft 说明 Vista 布局当前具有自定义定位行为，但可能改变，因此这里以实际定位结果验收，不仅依赖该标志。[FOLDERVIEWOPTIONS](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl/ne-shobjidl-folderviewoptions)

定位采用 [受支持的 Shell 接口](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview-selectandpositionitems)，没有写远程进程内存、直接操作桌面 ListView、修改注册表、移动桌面文件或重启 Explorer。

## 解耦复查

结论：**通过，本次图标整理范围内**。已复查最终实现及 App → CodexPlanner/DesktopIconService、DesktopController → WindowsActions → DesktopIconService → IDesktopIconView 的直接调用链。

- Core 仅拥有受约束动作和纯布局算法，不包含 WPF、COM、PIDL 或存储路径；Desktop 单向引用 Core。现有组件协议和版本不变。
- Shell 适配器拥有图标身份、名称、坐标、选项和原生资源；每次操作获取视图，COM 对象去重后按逆序释放，PIDL 在重读及退出时释放，构造失败也清理。服务通过可替换视图验收外部边界。
- 服务拥有固定路径备份、恢复和事务式回滚；纯算法先计算完整布局。失败/取消恢复本次之前状态，已有备份回写；恢复失败保留可用备份并明确报错。配置摘要只有白名单方向/间距，规划器经显式只读委托获取，无法读时不影响其余指令。
- App 显式提供本程序窗口占用矩形；布局使用调用时快照，不向窗口或组件控制器反向写入。新动作经现有完整预检和平台执行入口，没有新增事件总线、全局管理器或循环项目引用。

保留项：Shell 调用和窗口查询在 WPF STA 线程；布局避让只针对整理时已经显示的本程序窗口，之后移动/出现组件需重新整理。Shell 显示器布局及图标身份可能变化；旧身份不按名称猜测，屏幕改变时拒绝旧坐标恢复。当前多屏、其他 Windows 版本和自动排列开启的整体影响未验证。
