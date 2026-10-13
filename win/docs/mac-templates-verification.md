# 桌面模板与简洁入口验收 · 2026-10-12

本页记录上一单元。用户后续要求底栏可点击/拖入拖出、去掉背景和名称，并加入旋转的三角条纹标志；当前行为与最新证据见 [底栏与标志验证](dock-interaction-verification.md)，不再沿用此页“无按钮/无拖动”的底栏约定。

本次交付底部 Mac 风格展示栏、四套完整桌面布局、真实时钟/日期及个人模板保存/调用。用户最新要求落实为 400×88 单个输入框：无标题、状态、示例、成功回执；必要澄清/失败提示在框内显示，输入时让位。采用系统字体、单层边框、克制留白和浅/深配色；不添加按钮、滑块或手动拖动。

参考 [Nexus](https://www.winstep.net/nexus.asp)、[Seelen UI](https://seelen.io/apps/seelen-ui) 和 [Rainmeter 布局](https://docs.rainmeter.net/manual/getting-started/using-rainmeter/) 原则重新实现，来源随模板写入 builtin.json。它们不是第三方皮肤或脚本。功能入口、配置路径及复现命令集中在 [RUNBOOK](../RUNBOOK.md)，实施约定见 [计划](plans/mac-templates-v01.md)。

## 实际证据

证据保存在 Git 忽略的 artifacts/evidence/mac-templates/，未保存 AI 登录凭据或测试配置。测试实例使用独立数据目录；真实图标测试最终恢复最初的位置/标志，正式配置没有被测试模板覆盖。

| 检查 | 结果及证据 |
| --- | --- |
| Core 边界与回归 | 79 项通过，包括参数白名单、快照隔离、窄屏/避让、完整预检、保留实际组件 ID、归一化位置、时钟数量及坏模板拒绝 |
| Release 构建与发布 | 构建 0 警告/0 错误，发布退出 0；release.json 保存发布 DLL SHA256 和启动回执 |
| 发布版原生完整模板 | final-native/look-smoke.json：四套组件/Dock/图标布局，隐藏释放容器、时钟删除停止定时器及撤销重建、磁盘保存、原图标恢复通过 |
| 配置/表面/Shell 替换检查 | final-native/look-service-smoke.json：个人捕获、重载、深拷贝、显示/存储/图标失败及取消回滚、未知模板预检、内置模板保留、释放通过 |
| 真实 AI 保存和调用 | ai-rain/look-ai-smoke.json：深色 Mac、底栏 52、只保留 VS Code/B 站、保存“夜猫工作台”、切换专注办公，再按名称恢复个人模板通过；实际 Shell 图标恢复通过 |
| 真实 AI Rainmeter 复合请求 | rain-after/rain-ai-smoke.json：一句话“换成清爽 Rainmeter 风格，把时钟字号调到 50，再保存成我的清晨桌面”生成 apply_template、set_font、save_template，实际执行通过 |
| 发布版简洁入口 | final-input/input-smoke.json：原生嵌入、400×88、单输入框、空闲/处理中/成功无字、框内澄清、输入让位、规划和执行错误可见、取消后恢复均通过；该模式使用替换规划器，独立于真实 AI 检查 |
| 发布版关闭 | final-close/close-smoke.json：真实请求途中关闭等待取消/临时目录清理，通过 |
| 无曲歌词回归 | music-visibility-smoke/music-visibility.json：替换音乐源验证无曲收起、有曲恢复、暂停保留、隐藏期间细调、独立副本、删除不恢复及释放通过；不证明网易云实际客户端兼容性 |

真实 AI 检查在入口缩小前完成；随后只修改入口反馈显示及坏模板/时钟数量的错误提示，发布版重新通过完整原生布局、入口状态和关闭检查。模板及规划器行为未在该阶段改变。

实际联调发现“模板创建时钟后同一句调整字号”被规划器按旧快照过早拒绝。修复后规划器保留结构/白名单校验，Controller 先扩展模板，再完整校验所有动作与平台模板目录，所有副作用仍发生在完整预检后；相同真实 AI 请求重跑通过。

## 视觉验收

已查看发布版实际 WPF 控件渲染：final-input/idle.png、success.png、clarification.png、error.png，以及 final-native/ 的浅/深时钟与底栏。空闲与成功入口只有浅色圆角边框；提示可读、输入时消失；时钟/日期层级清楚；底栏使用本机 Codex/VS Code 图标和本地 B 站标记，未找到的安装位置明确标示。

这些 PNG 是实际运行控件的渲染，未包含整个桌面或原生圆角裁剪。探针核验自有容器、Progman 父层级、可见样式、alpha=255 和 SoftwareOnly；它们不能代替当前新版 Win+D 的完整桌面像素观察。此前原生容器的实际可见/可输入已由用户确认，本次新底栏/时钟及缩小入口的完整桌面效果尚无新的用户回执。

## 解耦复查

范围为本次 diff、MainWindow → Planner/Controller → WindowsActions → DesktopLookService/DockHost/IconService，以及 WidgetHost/WidgetWindow 的时钟显示及退出路径。

结论：通过，整体模板事务有明确保留项。

- Core 项目没有 WPF、Win32、Codex 依赖；组件状态/撤销只归 Controller，模板记录、组件展开及 Dock 避让为纯计算。外部扩展接收副本，不反向调用 Controller；保存个人模板通过执行时明确快照捕获。
- DesktopLookService 只拥有固定 look.json、底栏与个人目录；ILookStore 和 IDockSurface 提供本次需要的失败替换入口。配置及嵌套数组副本经检查隔离；拒绝未知模板、任意皮肤脚本与任意保存路径。
- DockHost 拥有窗口、异步图标加载和取消源，销毁后通过身份/生命周期检查丢弃迟到回调。图标后台读取释放 COM/HBITMAP，冻结图片后回 UI；时钟定时器关闭时停止并解绑。原生容器释放及退出回归通过。
- MainWindow 只管理请求及框内反馈，不拥有模板存储或新全局状态；输入探针的替换规划器只在显式测试入口注入，正常程序仍使用 CodexPlanner。
- 模板有组件、Dock、图标三个既有状态边界；完整预检统一进行，执行遵守原有部分完成语义。Dock/图标失败或取消各自回滚，先完成的组件保持可撤销。当前不提供三个配置文件的全局原子事务，不能据测试通过宣称整体回滚。

## 保留项

只在本机 Windows 11 主屏验证；完整布局在极窄屏、多屏、热切换及 Explorer 重启后的恢复待验证。当前调用四套内置/个人模板，AI 创新限于已有元素的新组合；任意 Rainmeter 皮肤导入、运行时搜索/下载、全新组件及壁纸生成仍未实现。没有歌曲时保留歌词配置但不显示界面。

本机接入位置未找到 Word/网易云，不代表确认未安装；自定义安装路径后续支持。Codex Store 图标读取成功，按注册身份激活已接入但本次未自动打开应用，实际激活待验收。没有修改 Windows 任务栏或壁纸。
