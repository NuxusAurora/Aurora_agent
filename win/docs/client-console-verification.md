# 客户端控制台验收 · 2026-10-13

## 交付范围

按用户控制台参考图保留「用量信息 / API keys / 充值 / 账单」四栏，沿用 Aurora 品牌。底色取最后一张参考图的深蓝灰 `#242a2e`；固定侧栏、额度卡片、分档图表和明细表配合系统字体、克制圆角与可见焦点。320/390 窄屏改为顶部导航、纵向卡片和表格内部滚动。

背景使用低亮度星点与近邻细线。鼠标位置产生每轴约 ±8px 的目标偏移，按星点深度缓动；离开/失焦后回到原位，没有持续空转。触屏不触发动效，减少动画时静止，页面隐藏/离开时停止 RAF。Canvas 不接收点击，不读取账号、额度或网络。

用户要求移除解释性文案：登录、注册及控制台删除介绍、引导、额度规则和实现说明长句，只保留标题、字段、操作、输入约束及必要状态；API key 与支付简短标记「未接入」，无虚构密钥、订单或支付金额。规则已写入工作区根 `AGENTS.md` 和本机全局 `C:/Users/jacky/.codex/AGENTS.md`。

## 入口与源码

- `/client/`：个人控制台；`Auth/client.html`、`client.css`、`client.js`。
- `/auth/login`、`/auth/desktop?request=…`：既有登录/注册；`Auth/index.html`、`style.css`、`app.js`。
- `/auth/stars.js`：两种页面共用的装饰背景。
- `GET /client/usage`：`BrowserLoginSite` → `ClientAccess.Usage` → `TokenLedger.Activity(LedgerAccess)`，最近最多 500 条个人记录，倒序且只读。
- `tests/Aurora.ClientConsoleChecks`：有界历史/身份隔离专项检查及隔离预览；测试连接回调仅存在于此检查程序，不在正式网关。

筛选、图表和 CSV 只统计保留记录中的所选时段；累计用量来自真实账本。供应商未知用量保持「未确认」，估算扣额单独标记。时间按浏览器本地时区显示。当前额度仍由管理员设置，在线支付与自助 API key 未接入。

## 验证结果

使用已提交基线 `ea1ccdbc34258f97d6006681b9c5c6fd74ea85b5` 加本次完整源码建立隔离快照；未编入其他聊天尚未提交的桌面/恢复/持续任务改动。输出和证据不提交 Git。

| 验证 | 实际结果 |
| --- | --- |
| 客户端专项 | 32 项通过：匿名 401、双账号历史隔离、HTTP 身份覆盖无效、Cookie 不授予管理员权限、只读不扣额、500 条截断保留累计值、密码重置/停用/过期/撤销失效、资源/CSP/no-store |
| 既有网关回归 | 289 项通过，替换供应商；在星点资源与文案收尾前运行，服务端用量实现相同 |
| JS / Release | app.js、client.js、stars.js 语法检查通过；隔离 Release 发布通过 |
| 实际浏览器 | 登录/注册、四栏、29 条用量、未知输入/输出、零额度/空图/禁用导出、退出、账号连接回传通过 |
| 筛选与 CSV | 近 7 天 Aurora-pro 为 3 条 / 9,660 Token；实际下载 CSV 的三行分别 1,120 / 3,220 / 5,320，与表格一致 |
| 视觉与鼠标 | 1280×900、390×844、320×760 已实际检查；两档窄屏文档及导航无横向溢出；星点低亮度连线可见，鼠标左右移动时轻微偏移，前后截图已保存 |

证据：`artifacts/evidence/client-design/`。当前外观以 `usage-stars.png`、`login-stars.png`、`register-stars.png`、`usage-narrow-stars.png`、`keys-stars.png`、`recharge-stars.png`、`bills-stars.png` 为准；`stars-left.png` / `stars-right.png` 为鼠标响应，`console-checks.json` / `gateway-checks.json` 为检查回执，`browser-callback.json` 为单次码兑换成功，`filtered-usage.csv` 为真实下载。系统减少动画设置未在 OS 界面切换验收，已复查代码分支。

复验命令（从 `win/` 运行，使用独立输出目录）：

```powershell
rtk proxy dotnet run --project tests/Aurora.ClientConsoleChecks -c Release -- --checks <独立绝对目录>
rtk proxy dotnet run --project tests/Aurora.ClientConsoleChecks -c Release -- --preview <全新独立绝对目录>
rtk proxy dotnet run --project tests/ClearDesk.GatewayChecks -c Release -- <独立绝对目录>
```

## 解耦复查

结论：本次范围通过。逐项检查了新增路由、ClientAccess 调用链、Ledger 查询、网页数据渲染及背景生命周期。认证身份只从有效 Cookie 与 `AccountStore.Profile` 得到；HTTP 无额度选择器。账本锁内返回记录快照，网页仅拿投影记录，不取得 TokenId、桌面 Bearer、密码或供应商 Key。额度读写和累计结算仍归账本，网页不产生支付或密钥。

星点只拥有自己的 Canvas、鼠标状态和 RAF，认证脚本无背景依赖；pagehide 停帧，BFCache pageshow 恢复，减少动画变更清零。用量请求拥有超时/AbortController，页面离开取消，ResizeObserver 断开/恢复；DOM 文本使用 textContent，图表使用本地 SVG，无外部库和浏览器持久凭据。保留既有 Cookie/Origin/CSRF、单次码/S256、原生候选/DPAPI 保存边界；Core、Engine、桌面工具和 Mac 无本次改动。

## 当前预览与限制

可保留预览为 `http://127.0.0.1:50619/client/`，测试宿主 PID 46356，输出 `artifacts/client-console-preview/`，合成账号/用量位于 `C:/Users/jacky/AppData/Local/AuroraClientPreview/client-design-20261013-e9a4/`。浏览器已打开 `preview_user` 测试账号。该宿主仅监听回环；不连接真实供应商，不使用生产数据。新进程会选择新端口，地址以测试数据目录 `endpoint.txt` 为准。

未部署生产、未替换正式桌面包。文档目录内的首轮预览种子遭账本原子移动 AccessDenied；已改用 AppData 独立测试数据目录并成功启动，未修改权限或保护设置。真实生产账号/模型调用、支付和 API key 不作为本次验收。
