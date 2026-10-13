# Handoff

## Completed
- 独立 Mac 源码位于 mac/；平级 win/ 为原 Windows 项目。Electron44.7.0、macOS13+、arm64/x64。紧凑聊天/记录/light-pro/网页账号、钥匙串密文、独立上下文、组件/模板/底栏、Music/Spotify+LRC和13工具已实现。
- 30项Node行为、JS语法与10项独立Mac网关检查通过；实际360×440浏览器界面检查展开/pro/多行/忙碌/失败，视觉证据与包校验见 docs/verification.md。
- 官方运行时SHA-256通过；两个.app ZIP保持Unix执行位和框架链接，已校验Mach-O架构/Info.plist/入口/ZIP。包在 artifacts/，不提交生成物。
- 解耦复查：有保留项。domain→纯规则，gateway→HTTP/工具契约，storage→原子持久/加密入口，tools→确认/平台适配，main→组合，renderer→限定IPC；没有../win引用。Mac系统生命周期的真实验证尚缺硬件。

## Uncommitted
- artifacts/和node_modules/为本地生成物，按规则不提交。

## Next
- 在实际 Mac 解压后运行安装脚本，完成 RUNBOOK.md 中的硬件验收；Developer ID签名/公证需要Mac和用户证书。
- 启动或部署本目录独立Mac网关5285，创建此服务自己的管理员/账号、配置供应商Key并分配额度后验证真实模型；未部署到现用Windows服务。

## Other
- Finder显隐会重新加载Finder，只读回设置不代表像素已经完成。截图采集窗口屏幕矩形，可能含遮挡；文字模型不能看图。JXA依赖目标应用开放辅助功能；不支持的控件明确失败。
- Windows同时有恢复与桌面创作任务，源码和活动记录保留。迁移只提交原d650c91文件重定位，后续功能不纳入Mac或迁移提交。
