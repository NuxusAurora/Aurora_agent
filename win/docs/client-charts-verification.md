# 客户端图表验收 · 2026-10-13

## 当前行为

`/client/#usage` 已移除请求明细表。消费额度继续使用 Token，右上角可切换「模型 / API Key」；模型模式按记录的实际 `model` 聚合，同一天仅一根柱，各模型上下堆叠并使用固定颜色。相同模型的 light/pro 请求合并为同一段，档位只作为既有筛选条件。API Key 模式显示「API Key 未接入」，总数为横线；不推断 Key 身份或显示伪造用量。

消费额度、每日请求次数、每日输入/输出三张图均可鼠标悬停，显示日期、当日总数及分类数值，带竖向参考线；请求图同时显示定位点。移出图表、切换页面或失焦隐藏提示。Tab 可聚焦图表，左右方向键逐日浏览，Home/End 跳至首日/末日，Escape 关闭提示。零用量显示「暂无用量」；未知输入/输出保留已知部分并带「+」，估算扣额使用简短状态。

沿用深蓝灰底色与轻微鼠标响应星点；采用克制的分段选择、系统字体和可见键盘焦点。390/320 窄屏提示框限制在图表内部。背景和认证/连接流程沿用[初版客户端控制台](client-console-verification.md)，本次没有修改其数据边界。

## 源码与复验

- `src/Aurora.Gateway/Auth/client.html`、`client.css`：分组选择、提示框和响应布局。
- `Auth/client.js`：筛选、分组选择、读取和图表实例生命周期。
- `Auth/charts.mjs`：纯按天聚合、模型颜色域、SVG 与实例内悬停/键盘状态。
- `BrowserLoginSite.cs`：新增 `/auth/charts.mjs` 的同源嵌入资源路由，保留 CSP/no-store。
- `tests/Aurora.ClientConsoleChecks/Program.cs`：隔离测试宿主和合成双模型预览；`charts.test.mjs`：聚合行为测试。

从 `win/` 执行，使用新的独立测试目录：

```powershell
rtk proxy node --test tests/Aurora.ClientConsoleChecks/charts.test.mjs
rtk proxy node --check src/Aurora.Gateway/Auth/client.js
rtk proxy node --check src/Aurora.Gateway/Auth/charts.mjs
rtk proxy dotnet run --project tests/Aurora.ClientConsoleChecks -c Release -- --checks <新的独立绝对目录>
rtk proxy dotnet run --project tests/Aurora.ClientConsoleChecks -c Release -- --preview <新的独立绝对目录> 50619
```

省略端口时选择随机回环端口，实际地址写入测试目录 `endpoint.txt`。既有合成数据使用 `--serve <既有独立目录> 50619`，不会重新创建种子；这两种启动方式仅在专项测试程序内。

## 功能与视觉验证

使用已提交 `684365c865ee8f7022d5d3b4eddcd25a58d55b53` 加本次源文件建立隔离快照，未编入其他聊天的未提交桌面任务。后续并发提交未改变本次构建输入；证据的源码摘要保存在 `artifacts/evidence/client-charts/source-hashes.json`。

| 验证 | 实际结果 |
| --- | --- |
| 聚合测试 | 8 项通过：同日模型合并、同模型跨档位合并、空日期/范围外记录、本地午夜、未知用量、未知模型、筛选颜色稳定和输入不可变 |
| 客户端专项 | 36 项通过，包含初版身份/历史隔离和失效检查、只读不扣额、500 条截断、新模块资源/no-store、移除明细及分组控件 |
| 静态与构建 | 两个 JS 文件语法检查通过；隔离 Release 发布成功 |
| 同日堆叠 | 合成账号 37 次请求 / 94,400 Token；8 天有双模型，DOM 确认当天各段 x 坐标一致；10/13 提示 1,500 Token = alpha 380 + beta 1,120 |
| 三图提示 | 消费图上述分段；请求图 10/13 为 2 次，模型各 1 次；输入/输出为 1,220 / 280；10/09 未知部分显示 380+、300+ / 80+，不冒充完整值 |
| 切换与筛选 | API Key 模式显示未接入，返回模型正常；近 7 天 pro 为 4 次 / 10,040 Token，仍保持 beta 蓝色 |
| CSV / 空数据 | 实际下载 4 行，扣额 1,120 / 3,220 / 380 / 5,320，总数与图表一致；零账号提示 0 Token / 暂无用量，导出禁用 |
| 键盘与尺寸 | End/左方向键/Escape 实际验收；1280×1050、390×844、320×844 实际检查，窄屏文档无横向溢出，提示框在图表内；浏览器日志无警告/错误 |

证据位于 `artifacts/evidence/client-charts/`：`stacked-hover.png`、`request-hover.png`、`io-hover.png`、`io-unknown.png`、`api-key.png`、`filtered.png`、`narrow-390.png`、`narrow-320.png`、`zero.png`、`filtered.csv`、`console-checks.json` 与聚合测试回执。截图包含明确的测试模型名，不代表生产用量。初版 289 项网关回归结果保留在原验收，本轮未重复运行全部网关回归。

## 解耦复查

结论：本次范围通过；此结论与功能测试分别成立。复查最终 diff、`client.js → charts.mjs` 调用链和新增资源路由：client.js 继续拥有账号请求、筛选/分组及取消源；聚合函数只接收记录快照、日期和模型域，不修改输入，也不依赖 Cookie、网络、存储或服务端账本。颜色域从完整只读记录得出，筛选不会使现有模型换色。

每个图表实例只拥有 SVG/tooltip 及其监听器。重绘先 destroy 旧实例，失败清空旧数据和图表，导航 hide 提示，pagehide 断开 ResizeObserver、销毁图表并取消请求，BFCache pageshow 重新加载。提示文本使用 textContent，无外部图表库或全局事件总线。ClientAccess、AccountStore、TokenLedger、桌面连接、Core/Engine/工具和 Mac 无本次实现改动。

## 当前预览与限制

当前预览为 `http://127.0.0.1:50619/client/#usage`，输出 `artifacts/client-charts-preview/`，合成账号/用量目录 `C:/Users/jacky/AppData/Local/AuroraClientPreview/client-charts-20261013-b73e/`。启动脚本 `artifacts/client-charts-preview/preview.ps1` 复用既有合成数据，当前进程以该目录 `preview.pid` 为准。已打开 preview_user；宿主仅监听回环，不连接真实供应商，不使用生产数据。

未部署生产、未替换正式桌面包。人民币账单和 API Key 用量未接入；鼠标和键盘已实际验收，触屏交互未做设备验收。临时源码/构建副本完成后清理，保留预览输出、合成数据和证据用于查看；生成文件不提交 Git。
