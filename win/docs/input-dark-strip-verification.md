# 深色单行输入条 · 2026-10-12

按用户参考图压成单行薄条：窗口为 360×44 WPF 逻辑尺寸，可见圆角条约 348×32；深灰底、浅色文字与标志。沿用系统字体、圆角、单个输入框、框内提示和周期动画。原生容器仍按窗口实际尺寸定位/避让，采用原来的不透明软件合成。源文件为 `src/ClearDesk.Desktop/MainWindow.xaml`，启动入口见 [RUNBOOK](../RUNBOOK.md)。

`InputSurface/InputInk/InputMuted/InputStroke` 画刷归窗口局部资源，不修改 App 全局色彩、组件偏好或持久化格式。长输入不换行，隐藏滚动条但可横向滚动；澄清/错误单行省略显示，开始输入后让位。没有增加按钮、标题或装饰效果。采用苹果设计原则的清晰对比及紧凑留白，并按 avoid-ai-design 的 app-component 范围局部调整。

证据保存至 `artifacts/evidence/input-dark-strip/`。正式包从已提交、已验证底栏的 `663c4f5` 加本任务 XAML 构建，不包含并发权限接入的未提交代码；保留其他任务源文件与记录。`base-commit.txt` 和 `release.json` 保存对应基线、XAML/DLL 摘要与正式进程。

- Release 发布退出 0；实际发布包运行既有 `--input-smoke` 通过，宽高为 360×44，空闲/成功无回执、澄清/错误可见、输入让位、取消、周期动画和退出清理通过。
- 已查看实际编译版的 idle.png/error.png/thinking.png：单行薄条、文字与浅色标志清晰，旋转时没有被压低的布局裁掉。input/input-smoke.json 的原生检查为桌面嵌入、可见样式、alpha=255 不透明合成、SoftwareOnly 与圆角区域。
- contrast.json：输入和标志约 14.55:1、提示约 8.07:1，均高于普通文字 4.5:1。view-preview/ 是独立 XAML 外观预览（移除了事件处理），单行长输入的横向滚动能力已读回；它不证明真实 AI 或人工键盘输入。
- 正式目录与验收目录 DLL 摘要一致，程序已重新打开。WPF 渲染和窗口样式不等同于完整桌面截图；本轮向用户征询实际 Win+D 后的宽度观感，尚未记录回执。

边界复查：**通过**，限于 MainWindow 的局部资源、尺寸与输入/反馈排版，以及 App/DesktopLayer 按实际窗口尺寸挂载的调用。只有 XAML 外观发生变化，没有增加 Core/规划器依赖、异步状态、订阅或资源清理责任；既有动画与请求 finally 未改。Core、AI 权限和底栏测试结果不算本次新验收。
