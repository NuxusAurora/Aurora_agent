# Fold-Castle 启动入口下线（2026-10-15）

已从当前网站 Fold-Castle 卡片移除“打开游戏”链接、空操作容器、私人预览提示及闲置 GAME 地址常量。保留介绍、标签、导航和原视频。仅修改静态展示，不涉及游戏托管站点、账号、网关或客户端。

补丁：`win/scripts/server/remove-foldcastle-launch.py`。持有服务器共用发布锁并核对原片段后写入，写入失败恢复；独立备份 `/var/backups/nuxus-homepage/remove-foldcastle-launch-20261015/`。当前站点 `/var/www/nuxus-homepage/releases/v16-20261014-04-cn`，首页 app 版本 `20261015-no-foldcastle-launch1`。

验证：`node win/scripts/server/check-foldcastle-launch-removed.cjs` 通过。公网首页与版本化模块 HTTP 200，线上模块 JS 语法通过，游戏地址和启动链接已移除，卡片及视频调用保留。未进行实际浏览器视觉或播放验收。

解耦复查通过：移除范围仅限作品渲染模板及其无其他调用者的地址常量；未新增依赖、状态、订阅或资源生命周期。保留网站既有视觉样式，没有新增替代操作或说明文案。
