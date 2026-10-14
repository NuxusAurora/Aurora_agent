# 网页输入图标动效 · 2026-10-13

登录/注册页、个人页和管理页输入时，现有 Aurora 标志按输入事件的节奏旋转；快速输入加速，停输后沿原方向持续减速，在前方120°对称正位直接停止并恢复原始正三角形。减速途中再输入从当前角度与速度接续。转速上限600°/秒。粘贴按一次输入处理，同一时刻的自动填充和组合输入重复事件合并；没有读取或记录输入文本。

## 连续旋转自然停正（2026-10-13）

用户要求末尾在持续转动中自然回正。两端均在停输180ms后、标志仍在转动时，按实际转速v与角度a选取前方对称朝向b：`ceil((a + v * 0.35) / symmetry) * symmetry`，网页/light为120°，桌面pro为60°。沿同一帧循环，以`T=2*(b-a)/v`确定减速时长；`a+(b-a)*(2p-p²)`的起始速度与当前v相同，到正位时速度为零。时长随当前速度/相位变化，继续输入清除减速目标但保留角度/速度。

删除了旧版等待低速阈值后启动的420ms纠正曲线及其快照。新增四档输入节奏的逐帧回归明确验证同向、每帧位移单调减小、停止前没有暂停、终态正三角形；旧版反向帧先重现（约-0.112°），修改后20项全部通过，JS语法检查通过。实际浏览器隔离表单记录103次DOM变换样本，无反向，最终清除transform并回到正位；记录及截图在`artifacts/typing-natural-stop/evidence/web/`。页面整体布局和生产部署未由本轮变更。

解耦复查通过：仅替换原显示层的时间/角度/速度计算，RAF、事件边界、可编辑目标判定及输入隐私保持；没有新增计时器、监听器、依赖、业务调用或存储。原切框、减少动画、失焦/提交/隐藏/退出及续输检查全部通过。下方旧版16项/19项与420ms回位说明属于历史证据；当前停正行为以本节为准。

## 输入框切换修复（2026-10-13）

用户反馈输入期间换到另一个输入框会突然归位；原因是原focusout监听无条件reset。现在输入事件和焦点目标共用editableField判定：relatedTarget仍为可编辑文本/密码输入、textarea或contenteditable时，保留现有RAF、角度、转速及回位快照，继续原有减速；离开可编辑区域、提交、窗口失焦、隐藏/pagehide及减少动画变化仍清理。

新增鼠标/Tab切框、回位期间切到textarea/contenteditable以及非文本/只读/禁用目标回归。修复前两项明确失败（RAF从1归零），修复后19项全部通过，JS语法检查通过。真实Codex浏览器在使用相同脚本的隔离表单中验证账号→密码→备注→账号、Tab及离开输入区；切换前后均保留rotate，最终离开输入区清除transform。证据为`artifacts/desktop-typing-motion/evidence/web-focus/browser-results.json`与`switching-fields.png`。这是合成字段动效验收，未使用真实账号或提交认证；没有重复验证网页整体布局、没有部署生产。

解耦复查通过：只复用显示层可编辑目标判定与focusout的relatedTarget，不访问输入值、认证、存储或网络；没有新增监听器、计时器或跨页面状态。原减少动画、提交及退出清理19项回归保持。外观保持原有品牌几何和动效，只修复用户操作后的角度中断。

## 入口与复验

- `src/Aurora.Gateway/Auth/logo-motion.js`：独立显示层脚本。
- `Auth/index.html`、`Auth/client.html`、`Admin/index.html`：加载同一脚本。
- `BrowserLoginSite.cs`：`GET /auth/logo-motion.js`；沿用内嵌资源、同源 CSP 与 no-store。
- `tests/Aurora.ClientConsoleChecks/logo-motion.test.mjs`：输入速度、隐私、资源和生命周期检查。

从 Git 根目录运行：

```powershell
rtk proxy node --test win/tests/Aurora.ClientConsoleChecks/logo-motion.test.mjs
rtk proxy node --check win/src/Aurora.Gateway/Auth/logo-motion.js
rtk proxy dotnet run --project win/tests/Aurora.ClientConsoleChecks/Aurora.ClientConsoleChecks.csproj -c Release --artifacts-path "$env:TEMP/aurora-logo-checks/build" -- --checks "$env:TEMP/aurora-logo-checks/data"
```

## 实际验证

本轮16项动效专项及JS语法检查通过，新增慢/快输入的连续回位和回位中再次输入检查。Chrome 155实际静态预览确认最终清除transform并恢复正三角形，续输的首帧角度差约0.50°，1280×900及390×844最终画面已检查，窄屏无横向溢出、无脚本异常。本轮只改独立JS，未重复网关构建；首版36项客户端检查及隔离Release、三种网页入口和同源资源HTTP验证结果保留。没有新增文案、字体、配色、布局或依赖。

当前回位证据在 `artifacts/evidence/logo-motion/`：`typing-return-demo.webm`、`upright-wide.png`、`upright-narrow.png`、`return-results.json`及`return-unit-tests.log`。首版`typing-demo.webm`、四张页面截图、`browser-results.json`、`console-checks.json`作为历史证据保留，原视频末态不代表当前回位行为。测试账号和额度均来自隔离合成数据，未连接供应商。

## 解耦复查

结论：本次范围通过。检查独立脚本、三处 HTML 入口和资源路由的最终差异：页面只加载装饰模块，模块只订阅输入/生命周期事件并写品牌图片的 transform；时间只取 performance.now，未访问 value、InputEvent.data、网络、Cookie、浏览器存储、认证、账本或桌面状态。无反向调用和共享可变业务状态。

模块唯一拥有 RAF、角度、转速、回位快照与时间采样；全部品牌图片共用一帧。回位复用同一RAF，三角形120°对称朝向允许结束清除transform时视觉连续；新输入清除回位快照但保留当前角度，复位与生命周期边界同时清理快照。回位完成后释放 RAF 与 will-change；失焦、提交、隐藏、pagehide 和减少动画变化立即取消并恢复样式，BFCache pageshow 重新启用。非文本、只读和禁用控件不触发。浏览器负责页面卸载后的监听器释放，不增加计时器或持续后台工作。

设计复查按既有应用组件做局部调整：沿用系统字体、深蓝灰底色、已有焦点状态和品牌几何，只增加输入反馈及平滑减速，无新增模板装饰。Apple 指导只应用减少动画和克制反馈原则，平台专用评分不适用于网页。

## 交付与限制

本次只提交动效、脚本入口、测试和相关文档；其他活动任务的 API key/任务栏及文档改动保留。未部署生产、未替换桌面包；正式网页需在既有部署工作中发布包含这些内嵌资源的网关。独立测试服务、浏览器与临时构建结束后清理，保留上述稳定证据。
