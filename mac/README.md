# Aurora Mac

独立的 macOS 13+ 桌面助手。Windows 版在平级 `../win/`；本版本不引用它的源码、程序集、配置或账号数据库。

普通使用请解压 `artifacts/Aurora-mac-arm64.zip`（M 系列）或 `artifacts/Aurora-mac-x64.zip`（Intel），运行包里的「安装 Aurora.command」。该脚本复制应用到 `~/Applications/Aurora.app` 并做本机 ad-hoc 签名；已有应用时停止，不覆盖。应用含运行时，不需要 Node.js。当前包未做 Developer ID 签名或 Apple 公证。

点击左侧标志展开记录，在顶部切换 Aurora-light/pro 或打开账号。账号会打开独立 Mac 网关的个人网页；登录/注册后自动返回。新注册普通账号为零额度，需要该网关管理员调整额度。AI 未配置时明确报错，不提供演示回答或 Codex 回退。

支持聊天持久记录、独立语义上下文、时钟、小猫、Music/Spotify + LRC 歌词、纯布局模板、Aurora 软件底栏、Finder 图标设置，及 13 个具名文件/终端/网络/辅助功能工具。歌词连接从应用菜单启用；没有歌曲时隐藏。底栏默认关闭以使用 Mac 自带 Dock，可通过聊天启用；支持拖入桌面直接入口、排序与拖出移除，不移动文件。

当前已在 Windows 上验证逻辑、独立网关和浏览器 UI；真实 Mac 的启动、窗口层级、钥匙串、辅助功能/自动化/屏幕录制及音乐仍待验收。详细操作和验收见 [RUNBOOK.md](RUNBOOK.md) 与 [docs/verification.md](docs/verification.md)。
