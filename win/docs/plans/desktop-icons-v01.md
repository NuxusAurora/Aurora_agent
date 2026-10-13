# 桌面图标整理

用户要求 AI 自动排列图标并美化桌面。沿用清爽 Mac 风格和一个文字入口：说“整理桌面”默认在主屏右侧排成均匀网格，也支持左侧、紧凑/舒展间距和“恢复原来的图标排列”。实际调整 Shell 图标位置；文件、图标名称、壁纸和其他系统设置不属于本次范围。

## 职责和契约

- Core 新增受约束的外部动作 arrange_icons（target=right/left，anchor=normal/compact/spacious）和 restore_icons；纯网格计算接收屏幕区域、图标间距及占用矩形，输出坐标，空间不足时在执行前拒绝。
- Desktop 的图标适配器通过受支持的 IFolderView 接口枚举身份和位置、读回实际结果；只调整主屏图标，避开当前显示的本程序窗口。不会把 Shell 对象、PIDL 或文件路径交给模型。
- 原排列在固定数据路径 icon-layout-backup.json 原子保存，包含稳定身份、坐标及本次调整涉及的 Shell 标志；恢复匹配仍存在的图标，后加图标不受影响。新的成功整理替换上一份备份；组件撤销仍由既有 Core 控制器负责。
- 同一备份记录最近成功整理的方向和间距；只将白名单设置摘要交给规划器，使“再紧凑些”保留此前方向。实际图标身份、名称及位置留在本地；恢复后清除设置摘要，备份位置仍可再次恢复。
- Shell 读写可替换，算法和操作的失败/恢复可独立验收；生产每次操作获取视图，结束释放 COM 和 PIDL，不保留 Explorer HWND。自动排列等阻碍定位的标志在写入时调整，恢复或失败时恢复原值；中途失败/取消回到本次操作前状态。

## 实施和验收

1. 增加动作预检和纯算法，验证边界、避让、数量、间距及无空间情况。
2. 实现 Shell 读取、位置写入/读回及备份恢复，验证实际 DPI 坐标；先只读确认当前视图。
3. 接入已有 WindowsActions 和 AI 提示，保持唯一文字入口；通过替代 Shell 检查失败回滚、取消和备份。
4. 运行真实桌面整理/恢复验收及一次 AI 指令验证，查看实际排列；保留原排列备份，最后按用户本次请求整理。
5. 发布、更新运行和交接文档、复查依赖/状态/资源路径，本地提交；仅在当前远端已配置时推送一次。

必要保留项：Shell 调用在 WPF STA 线程，桌面变化可能使图标身份失效；恢复对已删除或改名的旧身份明确计数，不按名称猜测。首次覆盖主屏，其他显示器布局不变。实际 Shell 和视觉结果需运行时验收，不能以纯算法检查代替。

实现依据：[Microsoft 桌面图标定位示例](https://devblogs.microsoft.com/oldnewthing/20130318-00/?p=4933)、[SelectAndPositionItems](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview-selectandpositionitems)、[SetCurrentFolderFlags](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview2-setcurrentfolderflags)。
