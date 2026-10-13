# Aurora Mac

独立 macOS 13+ 版本，`mac/` 不依赖 `../win`。Electron 系统窗口 + macOS zsh/JXA 适配器，账户浏览器单次码/S256；凭据仅 main 通过 safeStorage 加密，不跨 IPC。自身 server/src 为独立 Mac 网关；默认回环5285、独立数据，禁止操作生产 Windows 服务。

沿用根目录任务登记和 Git 规则。不使用子代理。开始读取 README.md、HANDOFF.md、RUNBOOK.md 和 docs/plan.md。源码 main 组合层 → domain/gateway/storage/tools/platform，domain 不读取 Electron/网络/OS；renderer 不可读文件、执行Shell或拿Bearer。13个工具只接受固定JSON参数；外部文件、终端、网络/桌面每次原生确认；拒绝/失败停止后续执行。所有请求/登录/进程/监听在退出、取消、超时清理；未观察到效果不宣称成功。

界面延续 Aurora 深色360×44短条、顶部 light/pro/账号、向上记录展开与中心六边形/三或六个角块。采用系统字体、紧凑信息层级、明确focus、减少动画和完整错误文本。无歌曲时不显示歌词；仅已接入 Music/Spotify 与真实LRC。

运行 npm test、npm run check 及独立网关检查，检查实际 UI。当前主机 Windows，Mac 权限/窗口层级/钥匙串/音乐/截图必须标为真实硬件待验证；浏览器预览不能证明 Mac 运行。发布ZIP须校验官方Electron摘要并保留Unix执行位和符号链接；签名/公证需要Mac与用户证书，不伪造。生成输出 mac/artifacts/，忽略 node_modules/。
