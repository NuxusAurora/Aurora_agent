# Aurora Mac

独立macOS13+版本，mac/不依赖../win。Electron窗口及zsh/JXA适配，账号浏览器单次码/S256及API key登录。保存凭据仅main通过safeStorage加密，不出现在IPC结果/快照、聊天、模型或组件；用户key仅作为登录输入。Mac规划网关默认5285。用户授权共享账号/令牌/额度时由Windows账本单一拥有，通过受保护回环契约使用；禁止Mac读写Windows持久文件。模型/工具/源码独立。Windows5284与Nginx入口保持；后端切换必须按已授权范围及服务器锁执行。

沿用根任务登记/Git规则，不使用子代理。开始读取README/HANDOFF/RUNBOOK及docs/plan。main组合domain/gateway/storage/memory/tasks/tools/platform/browser/images/recovery/updates；纯domain/layout不读取Electron/网络/OS，renderer不可读文件、执行Shell或获取保存Bearer。50工具只接受固定JSON；外部文件/终端/网络/桌面默认按次原生确认；仅本人启用会话一键批准后普通操作可自动批准并记录风险，敏感/破坏性/不透明操作仍逐次确认，图片上传独立确认，拒绝/失败停止后续执行。退出/取消/超时清理请求、授权、进程、监听；未观察到效果不宣称成功。自编组件独立协议/存储/CSP沙箱，无宿主桥。任务中断不重放，恢复复验当前账号密码，更新仅用户手动点击。

界面延续 Aurora 深色360×44短条、顶部 light/pro/账号、向上记录展开与中心六边形/三或六个角块。采用系统字体、紧凑信息层级、明确focus、减少动画和完整错误文本。无歌曲时不显示歌词；仅已接入 Music/Spotify 与真实LRC。

运行 npm test、npm run check 及独立网关检查，检查实际 UI。当前主机 Windows，Mac 权限/窗口层级/钥匙串/音乐/截图必须标为真实硬件待验证；浏览器预览不能证明 Mac 运行。发布ZIP须校验官方Electron摘要并保留Unix执行位和符号链接；签名/公证需要Mac与用户证书，不伪造。生成输出 mac/artifacts/，忽略 node_modules/。
