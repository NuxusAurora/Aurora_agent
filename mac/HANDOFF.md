# Handoff

## Completed
- 2026-10-14 Mac1.1.0同步Windows ed65895、b08e284多模型及76bdede流式进度/插话：完整对话/归档、Markdown人格/记忆、任务检查点、账号/key、50工具、流式进度/处理中插话/会话一键批准、独立浏览器、沙箱组件、壁纸/整桌整理、选择恢复、手动更新及动效。M系列arm64包和配套.NET10网关在artifacts/1.1.0-sync，未部署或安装；来源、摘要及解耦保留项见[同步记录](docs/windows-sync.md)。
- 本轮54项Node、33项Mac网关及JS语法通过；18项真实Electron浏览器/沙箱/图片/取消检查使用Windows的43.4.0软件离屏替换运行时，不证明44.7.0 Mac硬件。9项真实主进程衔接fixture通过（加密/网络/确认为替身）。实际网页预览检查聊天/pro/多行/失败、登录/key、恢复、更新、提示及多模型管理。
- 下列30/10项与artifacts根目录ZIP属于2026-10-13的1.0.0历史，不代表本轮新版。
- 独立 Mac 源码位于 mac/；平级 win/ 为原 Windows 项目。Electron44.7.0、macOS13+、arm64/x64。紧凑聊天/记录/light-pro/网页账号、钥匙串密文、独立上下文、组件/模板/底栏、Music/Spotify+LRC和13工具已实现。
- 30项Node行为、JS语法与10项独立Mac网关检查通过；实际360×440浏览器界面检查展开/pro/多行/忙碌/失败，视觉证据与包校验见 docs/verification.md。
- 官方运行时SHA-256通过；两个.app ZIP保持Unix执行位和框架链接，已校验Mach-O架构/Info.plist/入口/ZIP。包在 artifacts/，不提交生成物。
- 解耦复查：有保留项。domain→纯规则，gateway→HTTP/工具契约，storage→原子持久/加密入口，tools→确认/平台适配，main→组合，renderer→限定IPC；没有../win引用。Mac系统生命周期的真实验证尚缺硬件。

## Uncommitted
- artifacts/和node_modules/为本地生成物，按规则不提交。

## Next
- 在实际 Mac 解压后运行安装脚本，完成 RUNBOOK.md 中的硬件验收；Developer ID签名/公证需要Mac和用户证书。
- 启动或部署新版独立Mac网关5285（候选artifacts/1.1.0-sync/gateway），配置本服务账号/额度/模型路由，再验证真实模型和工具端到端。未部署到现用Windows服务。Mac更新清单/包未发布，手动更新入口会如实显示不可用。

## Other
- Finder显隐及Dock自动隐藏会重载对应系统进程，设置读回不证明像素。截图矩形可能含遮挡；view_image独立确认后上传真实JPEG，供应商须支持图片。JXA/Quartz、系统近期记录格式及完整窗口生命周期需Mac实测。
- d650c91迁移历史保持；本轮独立功能移植不引用Windows运行源码/数据。并发Windows安装器和模型路由工作保留，不纳入Mac提交。
