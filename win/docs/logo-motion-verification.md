# 网页输入图标动效 · 2026-10-13

登录/注册页、个人页和管理页输入时，现有 Aurora 标志按输入事件的节奏旋转；快速输入加速，停下后平滑减速。转速上限 600°/秒。粘贴按一次输入处理，同一时刻的自动填充和组合输入重复事件合并；没有读取或记录输入文本。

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

14项动效专项通过；36项既有客户端检查及隔离 Release 构建通过。Chrome 155 实际键盘输入确认快输入显著加速、停输入后角度保持、减少动画即时停止；登录/注册、个人 API key 名称输入和管理登录输入均触发旋转。脚本匿名 HTTP 200、JavaScript 类型与 no-store 正确，浏览器无脚本异常。实际1280×900及390×844检查通过，窄屏无横向溢出；没有新增文案、字体、配色、布局或依赖。

证据在 `artifacts/evidence/logo-motion/`：`typing-demo.webm`、四张页面截图、`browser-results.json`、`console-checks.json`。测试账号和额度均来自隔离合成数据，未连接供应商。

## 解耦复查

结论：本次范围通过。检查独立脚本、三处 HTML 入口和资源路由的最终差异：页面只加载装饰模块，模块只订阅输入/生命周期事件并写品牌图片的 transform；时间只取 performance.now，未访问 value、InputEvent.data、网络、Cookie、浏览器存储、认证、账本或桌面状态。无反向调用和共享可变业务状态。

模块唯一拥有 RAF、角度、转速与时间采样；全部品牌图片共用一帧。停输入后释放 RAF 与 will-change；失焦、提交、隐藏、pagehide 和减少动画变化立即取消并恢复样式，BFCache pageshow 重新启用。非文本、只读和禁用控件不触发。浏览器负责页面卸载后的监听器释放，不增加计时器或持续后台工作。

设计复查按既有应用组件做局部调整：沿用系统字体、深蓝灰底色、已有焦点状态和品牌几何，只增加输入反馈及平滑减速，无新增模板装饰。Apple 指导只应用减少动画和克制反馈原则，平台专用评分不适用于网页。

## 交付与限制

本次只提交动效、脚本入口、测试和相关文档；其他活动任务的 API key/任务栏及文档改动保留。未部署生产、未替换桌面包；正式网页需在既有部署工作中发布包含这些内嵌资源的网关。独立测试服务、浏览器与临时构建结束后清理，保留上述稳定证据。
