# 请求结束同向归位 · 2026-10-13

用户确认反转发生在AI回复结束时。此前2babfe9只修复网页和桌面打字自然停正；请求结束仍走MainWindow.SettleMarkAsync，用Math.Round选择最近的120°/60°对称方向。前半段会选到身后，旧版本真实WPF采样从6°递减到0°，最终归位检查却仍通过。原失败证据保存在`artifacts/thinking-forward-stop/evidence/before/`。

本次改为Math.Ceiling得到前方对称正位。保留240ms收尾、同步恢复大小、思考优先、减少动画和既有取消/关闭清理。打字、点击和模式切换继续使用各自状态和时钟。TypingMotionProbe等待真实点击完成后续输，适配已完成的720ms点击动画。

## 验证

- 修复源码ff6d53b已在main。编码修正后，实际合并main 823744b重新独立构建，12个light/pro请求收尾相位、28项打字及关闭清理通过；证据在`artifacts/thinking-forward-stop/evidence/final-main/`。
- 正式1.0.3包从兼容发布提交f1a6770构建，12个收尾相位、28项打字检查、33项菜单/更新检查和23项安装助手检查通过。测试均使用独立数据和替换规划器/下载夹具，没有安装或关闭用户客户端。
- 收尾覆盖light/pro各5%、25%、49%、51%、95%与跨圈205%相位，检查每帧同向、结束正位及旋转/缩放时钟清理。取消和正常回复共用RunRequestAsync finally→SettleMarkAsync→ResetMark；成功、澄清、错误、退出和关闭路径已读取。
- 实际WPF PNG与连续采样已检查：360×44深色入口、系统字体、浅色品牌几何及完整图标保持，中心固定，角块向前旋转并恢复大小。没有新增文案、控件或装饰。减少动画分支保留，本机未实测关闭系统动画或其他DPI。

## 兼容发布与服务器

最新main的桌面整理功能需要配套网关，尚未部署生产。因此正式包以827a42e现用客户端基线，仅加入本次修复/专项探针和1.0.3版本号；Protocol、GatewayPlanner、App与原生工具保持基线，未增加旧网关不识别的组织能力字段。f1a6770已通过823744b并入main，主main保留已完成整理功能。正式包与main组合验收分别记录。

按[服务器发布流程](server-release-workflow.md)，1.0.3已发布到`/opt/aurora-updates/windows/1.0.3/Aurora-win-x64.exe`，原子清单为`/opt/aurora-updates/windows/latest.json`。完整自包含单文件为167851708字节，SHA-256为`a6be953600f6b0b10a8f5ae3c0ea1a835b93d98ad76b7365eadd6c37bae2cd9b`。部署回执确认网关业务二进制、网关数据及原有Nginx配置摘要保持；回退清单备份为`/var/backups/aurora-updates/aurora-client-update-1-0-3-thinking-forward-stop-82c1`。

服务器清单及health已读回。完整包首次读回因速度不足在180秒超时，收到86769307字节；同一不可覆盖版本路径HTTP Range续传完成后，全部167851708字节的SHA-256与清单一致，文件品牌Aurora及产品版本1.0.3+f1a6770也一致。`evidence/verification.json`确认本机app/exe仍为1.0.2且摘要未变，原PID32868保持运行。

本机保留1.0.2，不覆盖正式app/exe、不重启进程、不代点更新。用户手动「更多功能→更新→安装并重启」后才采用修复。真实安装与原账号/对话/记忆/组件恢复待用户手动验收，安装助手夹具通过不替代实际安装结论。

## 产物与复验

正式包、上传清单及服务器/本机证据在`artifacts/client-updates/1.0.3-thinking-forward-stop-82c1/`，其中`exe/Aurora.exe`为正式单文件，`evidence/typing/`、`menu/`、`installer/`保存专项结果；`publication.json`、`source.json`、`local-before.json`、`process-before.json`、`server-before.json`、`server-after.json`及`health.json`记录发布边界。动画历史及main证据保留在`artifacts/thinking-forward-stop/evidence/`，main-app内thinking-Light.gif、thinking-Pro.gif为真实控件采样预览。

复验用正式包的`--typing-smoke <独立目录>`；菜单专项`--more-functions-smoke <独立目录>`需要把同版本单文件复制为该目录download-fixture.exe。ThinkingStopProbe只由显式打字探针调用，不进入普通应用。

## 解耦与清理

通过，范围为SettleMarkAsync、StartThinking/ApplyMarkClock/ResetMark、RunRequestAsync finally及取消/Closing/Closed直接路径。只改变显示层归位目标，不增加状态、时钟、订阅、外部依赖或持久化；原等待源和代次保护保持。Core、Planner、Controller、网关、Mac及封存恢复内核没有本次功能改动。

服务器完整读回校验后，发布worktree已由Codex管理归档，Git登记及磁盘目录均移除；独立源码/构建缓存和重复验证包已回收，结果保存在正式证据目录cleanup.json。正式包和必要证据保留；其他任务的源码、文档、缓存和记录保持。
