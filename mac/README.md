# Aurora Mac

独立的 macOS 13+ 桌面助手。Windows 版在平级`../win/`；本版本不引用Windows源码/程序集，不读写Windows配置或账号文件。共享账号和额度只通过服务契约使用。

当前同步版本 **1.1.0**：旧的`artifacts/1.1.0-sync/Aurora-mac-arm64.zip`依赖「安装 Aurora.command」，可能被macOS隔离策略直接拦截，不再作为推荐安装入口。在实际Mac执行`npm ci && npm run package`会直接生成`artifacts/1.1.0/Aurora-mac-<架构>.dmg`；打开DMG后把Aurora拖到Applications。含运行时，无需另装Node.js。默认是本机ad-hoc签名，未做Developer ID签名或Apple公证；对外分发仍需用户证书和公证。

点击标志展开记录，在顶部切换light/pro；「更多功能」含登录、恢复、手动更新、会话一键批准、重启、关闭。服务器5285已上线，共用Windows账号/个人API key与额度，模型配置独立。支持浏览器账号和个人API key，显示当前任务活动，可在处理中输入最新要求调整方向。需要本轮配套独立Mac网关，旧1.0.0或Windows网关不能承载新能力。新注册普通账号仍初始0额度，共同管理员网页管理两平台账号/额度；模型连接与思考等级分别保存。AI未配置时明确报错，无Codex回退。

已同步完整对话/新对话归档、soul.md人格/memory.md记忆、持续任务、独立浏览器、沙箱HTML组件、壁纸/布局避让、近期软件底栏、Finder显隐、系统Dock自动隐藏、可选恢复和50工具。保留时钟/小猫/Music/Spotify+LRC、模板及入口拖放；无歌曲隐藏歌词，不移动桌面文件。

已验证逻辑、独立网关、实际网页预览和替换Electron运行检查。真实Mac启动、钥匙串、权限、窗口层级、视觉输入、近期记录、音乐和安装更新待验收。同步基线、检查及包摘要见[同步记录](docs/windows-sync.md)，操作见[RUNBOOK](RUNBOOK.md)。
