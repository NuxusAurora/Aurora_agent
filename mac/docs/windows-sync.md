# Mac / Windows 功能同步（2026-10-14）

基线：Windows `ed65895`及工作期间合入的`b08e284`（多模型配置）、`76bdede`（流式进度/插话），Mac原版1.0.0。来源/原始SHA-256集中在[sync-source.json](sync-source.json)。只修改mac/及自己的workbook条目；运行源码、数据、输出、网关实例独立。当时未部署或替换现用客户端；2026-10-14后续网关部署/共享账号改变见[共享部署验证](shared-account-verification.md)。

## 实施与边界约定

1. 核对最新 Gateway/Core/Protocol 来源并复制独立快照；提示、工具和服务身份改为 macOS，保留 5285 / 独立数据。移植账号/key、动态模型规格、额度提醒、记忆/人格/任务及创作协议。
2. storage 管原子存储/加密；conversation/memory/task 管状态；gateway 管请求/登录；tools 调平台/浏览器/壁纸；main 组合窗口/取消；renderer 只接安全快照。凭据和本地路径不交给组件代码。
3. 完整对话不截轮次/字符，归档先保存后发布；记忆只接受本句原话支持的稳定要求/明确遗忘。任务重启不重放未知操作，取消/失败停剩余工具。账号/key候选保存后采用。
4. 自编组件独立沙箱来源/存储，无宿主桥、文件/网络/跳转。整批预检避开聊天/底栏及主体，不以夹到边缘代替有效布局。浏览器独立会话，操作后读回；图片上传独立确认。
5. 恢复备份独立于文件工具，账号密码复验后按选项恢复；系统操作默认按次确认并读回；本人启用会话一键批准后普通操作可自动确认，敏感操作及图片上传仍逐次确认。不把配置读回当作桌面像素证明。
6. 更多功能：登录、恢复、更新、一键批准、重启、关闭；更新只按用户点击，独立 Mac 清单与包。M系列arm64 ZIP 验证版本、全部源码、Mach-O、Unix权限、符号链接和官方摘要。

## 验收

完整 Node 行为检查、JS语法、独立 Mac 网关检查；实际预览聊天/登录/提醒/自编组件及失败状态。审查最终调用链、状态归属、取消/销毁和平台隔离。主机 Windows：Mac 启动、钥匙串、权限、窗口层级、Music/Spotify、系统操作、安装更新、签名/公证保留真机待验收。

## 状态

源码同步及M系列1.1.0候选安装包；真实Mac硬件验收、实际供应商端到端和部署另行处理。

| Windows能力 | Mac对应实现 | 当前证据 |
| --- | --- | --- |
| 流式进度、处理中插话、会话一键批准 | 闭合状态标签，不输出思考/半成品；取消旧请求后保留原目标并采用最新原话；批准开关不持久化 | Node54/网关33；真实主进程9项fixture |
| 完整对话、新对话归档、人格/记忆 | 完整独立上下文、archive/、soul.md/memory.md原话校验 | Node保留全文、失败不发布、代码/凭据过滤 |
| 持续任务、浏览器、视觉操作 | 持久检查点、独立Electron会话/CDP、JXA/Quartz帧操作与后续验证 | 重启不重放；浏览器实际读回；Quartz待Mac |
| 自编组件、壁纸、布局 | 独立协议/CSP/存储，真实图片/单独上传确认，整批主体/聊天/底栏避让 | 实际Electron沙箱/图片；系统壁纸待Mac |
| 整桌整理、最近8个软件、任务栏 | 系统近期SFL记录、真实.app入口、Finder显隐、系统Dock自动隐藏 | 固定参数和源码检查；记录格式/系统设置待Mac |
| 账号/key、额度提醒、多模型 | S256/key候选加密后发布、个人key/提醒页、模型连接/八种思考等级及格式 | 真实Kestrel+模拟供应商；管理网页预览 |
| 选择恢复、更多功能/更新、动效 | 原始文件/设置备份+本人密码；仅手动更新；720ms整圈及同向停正 | 密码/选择/失败保护、源版本/架构/摘要检查；安装/动效真机待验 |

旧Mac与Windows不同：1.0.0实际使用保存的light/pro模型。迁移保留这些真实旧配置及显式环境模型变量，不套用Windows的“旧模型字段未使用”假设。新建网关默认Flash，后续由Mac管理员配置。

## 验证证据

- `npm test`：54/54；`npm run check`涵盖客户端、JXA语法、脚本/测试和网关Auth/Admin全部JS/MJS。
- `Aurora.MacGatewayChecks`：33/33。实际Mac身份Kestrel、50工具/新协议、账号/key/额度/密码、模型路由/等级/请求格式/版本冲突/密钥保留约束/旧Mac迁移、SSE状态白名单/不泄露思考/完整最终计划。供应商是隔离fixture，未消耗真实账户额度。
- `scripts/runtime-check.cjs`：18项真实Electron检查，包含DOM填写/选择/上传/短期身份/操作后验证、实际截图/JPEG、组件无Node/宿主桥、网络阻断/隔离存储，以及取消加载清理。使用既有Windows **Electron43.4.0软件离屏**替换运行时；44.7.0 Windows辅助下载遇TLS握手失败，未因此改Mac锁定版本。此证据不等于44.7.0 Mac启动或GPU验收。
- `scripts/app-check.cjs`：9项实际主进程/隐藏Electron窗口衔接检查，验证处理中插话、旧请求取消、只发布最新完整回复、状态收尾、会话批准与归档；密码加密/网关/原生确认使用fixture，运行时同为Windows43.4.0。
- IAB实际页面：360×440聊天/pro/多行/忙碌/失败，420×460登录/key，480×520恢复，420×290更新失败，300×64提醒隐藏；独立5287网关fixture管理员模型表/路由/编辑器检查。临时服务只用本任务数据，未操作5284/5286或生产服务器。
- 最终包验证：官方Electron44.7.0 darwinM系列arm64SHA-256，全部app/ui源码与package.json逐文件一致，版本1.1.0、Mach-O CPU、Unix执行位、framework符号链接、安装脚本及整个ZIP CRC。

## 解耦复查

**有保留项**，范围为本次Mac客户端/网关及直接调用链：domain/layout只有纯规则；storage负责原子文件与加密提交（提交前检查取消，保存后同步发布）；memory/tasks通过存储契约维护状态；gateway负责HTTP/授权/工具协议，通过注入执行器/检查点协调；browser/images/platform/visual各管自己的外部资源，main组合窗口/菜单/生命周期。renderer只接限定IPC，自编组件无桥、独立会话与CSP。对照最终调用链和测试，未引入Windows运行引用、循环依赖或组件代码读取凭据的通路。

保留main作为Electron组合层及现有组件事务；系统操作不进入组件撤销。浏览器/图片的实际运行以替换Windows运行时为界，macOS权限、窗口/进程身份、JXA/Quartz、Keychain、Spaces、Music/Spotify、SFL格式和安装更新尚待真机确认。恢复覆盖本程序记录的文件与显式设置，不承诺回滚任意zsh或远程网页操作。

## 交付与后续

M系列arm64ZIP、各自.sha256、arm64包验证JSON和.NET10网关候选在`../artifacts/1.1.0-sync/`；旧artifacts根包保持。新安装器经本人确认后备份旧应用，不替用户退出旧版，不写用户数据。Developer ID签名/公证未执行。

必须使用本轮独立Mac网关；默认5285，账户/额度/供应商配置独立。`gateway/`是当时的.NET10候选；正式服务器现在使用后续共享身份自包含版本，路径及回执见共享部署验证。Mac更新入口尚未发布，安装包可直接手工安装；将来手动更新清单契约为：

```json
{"version":"1.1.1","packages":{"arm64":{"path":"./1.1.1/Aurora-mac-arm64.zip","size":123,"sha256":"<64位小写十六进制>"}}}
```

size/摘要必须来自实际包，地址受HTTPS同源及相对路径限制；没有清单时显示不可用，不绕过证书验证。账号登录不自动检查更新。

本次按用户后续要求仅交付M系列arm64。最终包128049519字节，SHA-256：`d31c4bbf18e9df5e5bb9f6fb60dd2bdd5191b941a440f9afb7a13a106aaa4bc9`；29个客户端源文件逐一匹配，验证记录为`artifacts/1.1.0-sync/verification.json`。配套候选为平台无关.NET10 DLL（不是已部署服务）。

原生API依据：[Electron协议与隔离来源](https://www.electronjs.org/docs/latest/api/protocol)、[WebContents/CDP与捕获](https://www.electronjs.org/docs/latest/api/web-contents)、[Apple Quartz事件](https://developer.apple.com/documentation/coregraphics/cgevent)。源检查不代表Mac硬件效果。
