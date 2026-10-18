# Aurora Windows 本机控制 API

实现版本：2.0.16；已并入 main，正式安装到 C:/Users/jacky/AppData/Local/Programs/Aurora 并启动。API 默认关闭。

在 Aurora 中打开“更多功能 → 本机 API”，勾选“启用本机 API”。默认关闭，只监听 127.0.0.1。窗口显示实际接口地址与连接文件路径；复制/更换令牌均由本人在该窗口操作。关闭 API 会取消其未完成请求并释放它创建的工具上下文；已完成的外部影响不会回滚。

连接文件默认位于 %LOCALAPPDATA%/ClearDesk/control-api/connection.json，仅当前 Windows 用户和 SYSTEM 可访问，包含 endpoint、token、instance_id、pid。每次启用都会换实例和令牌。账号/网关凭据不从此接口返回。不要将连接文件、Authorization 头或令牌写入源码、聊天或共享日志。

## 快速调用

仓库提供只使用 Python 3 标准库的 scripts/aurora_api.py。它自动读取同一用户的连接文件，验证实际实例，只向 127.0.0.1 发送令牌，不使用代理、重定向或自动重放写入请求。

```powershell
rtk proxy python win/scripts/aurora_api.py application.status
rtk proxy python win/scripts/aurora_api.py --list --mode pro
rtk proxy python win/scripts/aurora_api.py --openapi
```

也可直接使用 PowerShell 的 HTTP 客户端；不要输出连接对象或请求头：

```powershell
$auroraConnection = Get-Content "$env:LOCALAPPDATA/ClearDesk/control-api/connection.json" -Raw | ConvertFrom-Json
$auroraHeaders = @{ Authorization = "Bearer " + $auroraConnection.token }
Invoke-RestMethod -Method Get -Uri ($auroraConnection.endpoint + "/v1/info") -Headers $auroraHeaders
```

Python 中导入该文件的 AuroraAPI；call 返回完整任务，包括 id、state、result，只有 succeeded 表示该项操作完成。open 类操作的完成表示原生交互已关闭或启动请求已发出，具体结果看 result，不等于已登录、已安装或网页内容已验证。

```python
from aurora_api import AuroraAPI

api = AuroraAPI()
print(api.call("application.status")["result"])
chats = api.call("conversations.list")["result"]["chats"]
chat = chats[0]["id"]  # 只使用实际列表返回的 ID
scope = api.call("tools.session.open", mode="pro", conversation_id=chat)
session = scope["result"]["tool_session_id"]
try:
    result = api.call("tools.list_files", {"path": "."},
                      mode="pro", conversation_id=chat, tool_session_id=session)
    print(result["result"]["output"])
finally:
    api.call("tools.session.close", mode="pro",
             conversation_id=chat, tool_session_id=session)
```

工具上下文用于跨请求保留窗口/浏览器元素及最近软件候选；不要为每条调用新建上下文。每个上下文独立，空闲十分钟可过期，调用中不主动过期；结束时显式关闭。Pro 使用指定对话的真实项目目录，Light 使用该 API 上下文独立的 Documents/Aurora/api-workspaces 目录。实际目录从 session.open 的 workspace 返回，不猜路径。

## HTTP 合同

所有路由要求 Authorization: Bearer <本机令牌>。不接受网页 Origin、cookie/query 令牌或非本机 Host。JSON 字段区分大小写，未知或重复字段失败；令牌不得放进 URL。

| 方法 | 路由 | 结果 |
| --- | --- | --- |
| GET | /v1/info | API/客户端版本、实例、就绪状态 |
| GET | /v1/capabilities | 每项功能的输入/输出合同、可用性、原因和交互类型 |
| GET | /v1/openapi.json | 与实际注册目录同源的 OpenAPI 3.1 |
| POST | /v1/operations | 接受任务，返回 202 和 job id |
| GET | /v1/jobs/{id} | 真实状态、结果或失败 |
| GET | /v1/jobs/{id}/events?after=0 | 按游标读实际进度，过期游标为 410 |
| POST | /v1/jobs/{id}/cancel | 请求停止，不承诺撤销已发生影响 |
| DELETE | /v1/jobs/{id} | 释放已结束记录和附件；保留幂等重放保护 |
| GET | /v1/jobs/{id}/artifacts/{artifact} | 取本任务实际登记的图片等输出，不接受任意文件路径 |

提交结构如下，target 仅在操作需要时提供：

```json
{
  "operation": "tools.list_files",
  "target": {
    "mode": "pro",
    "conversation_id": "<列表返回的32位ID>",
    "tool_session_id": "<session.open返回的32位ID>"
  },
  "arguments": { "path": "." }
}
```

写请求可带 Idempotency-Key。相同实例、相同键和相同请求返回已有 job；键冲突返回 409。已释放或过期的相同键返回 410，绝不悄悄重新执行。连续使用没有累计工具调用次数上限；服务器对并发请求及完成记录/附件缓存作资源约束，旧记录可过期。调用程序应保存需要的结果，及时释放大附件。

状态为 queued、running、awaiting_user、succeeded、failed、cancelled。接受任务不等于成功；失败可能带部分实际结果。HTTP 断线不取消任务，也不意味着未执行，恢复连接后查询原 job id。更换实例后不能重放未知副作用，需先核对实际状态。

## 功能目录

以 capabilities 返回内容为准，可附 mode、conversation_id、tool_session_id 查询当前目标。未接入、缺少对象或不适用于所选角色时 available=false 并提供原因，不能靠添加 target 字段获得额外权限。

- application.status/exit/restart；ui.show/hide/chat.expand/chat.collapse/help.open。
- projects.list/add；conversations.list/new/select/rename、draft.get/set、attachments.add/remove。新建后台对话不切换当前选中项。
- chat.send/steer/status/history/cancel/pause/new、draft.get/set。Pro 可后台操作指定对话；Light 聊天须当前处于 Light，接口可先显式 preferences.mode.set。外部请求带来源标记，不发布长期记忆变更。
- tools.session.open/list/close；tools.<注册工具名> 完整导出原生工具 schema，包含文件/Shell、网络、窗口/浏览器、图片/壁纸、桌面整理、Office/PDF 和成果。可用性仍取决于模式与真实适配器，旧隐藏能力不伪装成已启用。
- desktop.state/plan 和 desktop.<Actions.Kinds 中每项>，包括组件、字体/颜色/布局、自编组件、模板/底栏、图标、媒体/LRC、应用与网页、撤销和退出。写入提供 state 返回的 revision，版本冲突先重读，不绕过整批布局校验。
- preferences.get/personalization.set/mode.set/window_pin.set；results.copy/open/save。
- account.status/login.open/key.open/logout.open/quota.open；quota.get/reminder.show/reminder.hide。
- updates.status/check/open、recovery.summary/open、approvals.status/settings.open。

登录/更换 key/退出登录、恢复和更新安装复用原生界面；API 不接收恢复密码、导出账号 token、代点安装或批准危险操作，也不提供直接开启一键批准的操作。普通动作使用当前客户端审批模式；真实危险和未核验脚本始终保留既有单次确认。

## 例子：组件与后台聊天

```python
revision = api.call("desktop.state")["result"]["state"]["revision"]
api.call("desktop.set_clock_count", {"revision": revision, "count": 1}, mode="light")
submitted = api.submit("chat.send", {"text": "检查当前项目"},
                       mode="pro", conversation_id=chat)
print(api.events(submitted["id"], after=0))
completed = api.wait(submitted["id"])  # awaiting_user 时请在 Aurora 窗口处理
```

Shell 仍按原合同接收完整 PowerShell 与工作目录；没有自动提权或 OS 沙箱。恢复账号验证、受保护路径、浏览器短期 ID、文件覆盖检查、组件 revision、Light/Pro 隔离及真实进程取消均保留。API 默认不在局域网/公网监听，本次不部署服务器。

## 验证与交付记录（2026-10-18）

源码验证已通过：30 项 API 合同检查（含 Python 客户端真实 HTTP 联调及损坏连接文件释放）、24 项桌面 API 集成、231 项原生工具、149 项 AgentLoop、141 项 Core、23 项 Light/Pro 隔离；Desktop Release 构建零警告/零错误。API 集成实际验证文件读写、组件提交、草稿/模式保留、审批等待归属、取消、受保护路径、错误/部分结果、令牌轮换与停用清理；完整目录自动对比 NativeToolCatalog 与 Actions.Kinds。设置窗口已目检。

解耦复查通过，范围为本次直接调用链：Aurora.ControlApi 仅依赖后端合同与 ASP.NET，不依赖 WPF/Tools/Core/账号文件；Desktop 组合层连接现有 Hub/Session、NativeToolRuntime 和 Controller。Light、Pro 与 API 共用实际工具执行门锁及桌面提交协调；专用工具上下文保留跨调用短期 ID，结束/失败/取消各自释放。原有 WPF 组合层耦合保留，不扩大为全仓重构；Tools/Core 无 HTTP 反向依赖，封存恢复内核未修改。

回归使用隔离目录和测试规划器/HTTP 供应商；没有用真实账号请求付费模型，也没有通过 API 实际恢复用户数据或安装服务器版本。危险脚本只分类并拒绝，未执行。目录覆盖不表示每项外部软件都已在本机逐个验收，实际平台/角色不可用时能力目录会明确说明。

独立发布包统一验证：`scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <候选> -ValidationScript scripts/validate-control-api-candidate.ps1`。该脚本串行运行原生工具/连接/消息基础检查，再执行 API、审批、项目、模式、结果链接、模式说明和更新专项，临时项目在程序目录外，证据返回候选批准目录。最终 11 组均通过，批准绑定同一载荷摘要，耗时 76.93 秒。

首次候选的项目标题栏检查因屏幕截图被其他前台程序遮挡而失败，未批准安装；WorkWindowProbe 的原生边框截图已改为 PrintWindow 捕获目标 HWND，避免读取无关前台内容。修复后项目探针 61 项通过，保留首次失败回执并用新候选重新验证。另有失败回归复现连接 JSON 根节点损坏导致 Dispose 抛错，已增加类型检查，损坏文件不阻止释放实例锁，仍仅删除归属可核实的连接文件。

专项脚本准备更新探针要求的 download-fixture.exe，并复用既有 .NET SHA256 实现，兼容当前缺少 Get-FileHash 的 PowerShell。菜单断言已包含“本机 API”；菜单/更新使用既有 `--update-smoke` 的 37 项无原生鼠标路径。原生鼠标专项曾因前台窗口遮挡而拒绝操作，未计为通过，也未绕过目标进程核验。没有修改生产鼠标/菜单手势逻辑。

最终源码/交付为 c12a9a0c02d63b0e6fcea5f87df2ef66f581e265；首次功能合并 8bebf18 在 main 上通过完整逻辑与桌面 API 检查，清理与截图修复 f7dcf0d 在 main 上通过 30 项 API、24 项桌面 API 和 61 项项目窗口检查；仅探针/验证脚本后续变更 c12a9a0 在 main 上完成 Desktop 构建及 37 项菜单检查，未变的执行链沿用既有结果。正式自包含候选再次通过 24 项 API、16 项审批、61 项项目、5 项模式、45 项结果链接、12 项说明、17 项快捷更新和 36 项菜单/更新检查，以及三组基础检查。发布包与开发 apphost 的菜单检查数量因自包含分支不同而有一项差异。

候选、批准、Stage 交付和安装使用同一个 244942383 字节 EXE，SHA256 为 `24F1C259F52F903F00DF477364FD55F5697B40A6C95F782712CCC9BA6CE6AAFE`。正式版本 2.0.16+c12a9a0，安装启动 PID 26472，响应及可见窗口通过；安装前账号/项目/对话/设置数据摘要保持。安装脚本已校验并保留最近两份完整可恢复备份，未完成/未知备份不自动删除。后续复查 API 偏好关闭、连接文件不存在、本进程监听端口为零。

证据稳定保存在 `win/artifacts/public-control-api-20261018/`：`source-checks/` 为合并后复验；`candidate-complete/validated.json` 关联最终 11 组证据；`delivery/` 为同摘要交付；`install/local-install.json`、`post-install.json` 和 `backup-retention.json` 为正式安装、默认关闭与备份回执。候选失败的检查记录保留，错误捕获的无关前台图片已删除；任务构建缓存和工作区在完成后清理。本次未发布服务器，也未调用真实付费模型或通过 API 恢复用户数据。
