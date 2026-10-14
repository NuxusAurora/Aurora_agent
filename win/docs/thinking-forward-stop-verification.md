# 请求结束同向归位 · 2026-10-13

用户确认反转发生在AI回复结束时。此前2babfe9只修复网页和桌面打字自然停正；请求结束仍走MainWindow.SettleMarkAsync，用Math.Round选择最近的120°/60°对称方向。前半段会选到身后，所以旧版本真实WPF采样从6°递减到0°，最终归位检查却仍通过。原证据在`artifacts/thinking-forward-stop/evidence/before/`。

本次只将目标改为Math.Ceiling得到前方对称正位。保留240ms收尾、同步恢复图形大小、思考优先、系统减少动画和既有取消/关闭清理。打字、点击开合和模式切换继续使用各自状态和时钟。

## 验证与产物

在已提交91f6417的独立快照中仅叠加本次增量；不纳入活动桌面整理任务的源码。Release完整包与自带运行时单文件均发布成功。两种包各通过12个实际WPF请求取消收尾相位：light/pro各覆盖对称区间的5%、25%、49%、51%、95%及跨圈205%，检查每帧同向、结束正位与旋转/缩放时钟清理。两种包各通过既有27项打字检查和关闭清理。取消与正常回复共用RunRequestAsync的finally→SettleMarkAsync→ResetMark；生产成功、澄清、错误和关闭路径已读取。

期间main完成827a42e的720ms点击动画；TypingMotionProbe改为等待实际点击完成再续输，避免固定450ms等待不足。最终main组合及复验结果将在完成后补入本记录。

完整包在`artifacts/thinking-forward-stop/app/`，单文件为`artifacts/thinking-forward-stop/exe/Aurora.exe`。两种包的独立数据和证据分别在`evidence/app/`、`evidence/single-file/`，包含thinking-stop.json、typing-smoke.json、typing-close.json、连续角度及PNG。测试入口仍为`--typing-smoke <独立目录>`；ThinkingStopProbe仅由此显式入口调用，不进入正常应用。

已检查实际WPF初始/收尾中PNG：深色360×44入口、浅色品牌几何与图标完整显示保持，中心位置固定，只有角块旋转并恢复大小。此次采用既有app-component局部调整、克制反馈和减少动画原则，无新增文案/控件/配色或装饰。PNG与逐帧数据支持局部动画结论；本机未实测关闭系统动画设置或其他DPI。

## 解耦复查

通过，范围为SettleMarkAsync、StartThinking/ApplyMarkClock/ResetMark、RunRequestAsync finally及取消/Closing/Closed直接路径。只改变显示层归位数学目标，不增状态、计时器、事件、外部依赖或持久化；原等待源、ClockGroup和代次保护保持。Core、Planner、Controller、网关、Mac及封存恢复内核没有本次改动。ThinkingStopProbe使用隔离测试规划器，在真实请求中注入已知显示相位后取消；不修改业务状态或调用真实模型/工具。

## 交付范围

本任务候选和证据独立保存；当前运行客户端由并行点击动画任务更新，本轮没有关闭它或覆盖其正式app/exe，也没有部署服务器更新仓库。现用进程尚未采用本次修复包。其他任务未提交源码和文档均保留，只暂存本任务增量。
