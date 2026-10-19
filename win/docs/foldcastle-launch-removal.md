# Fold-Castle 展示维护

## 宣传片替换（2026-10-19）

已将当前官网及个人小屋的Fold-Castle媒体引用更新为用户提供的 `C:/Users/jacky/Downloads/spring-film-incomplete (1).mp4`，原始视频逐字节保留：92.543867秒、1280×720、H.264/AAC、42942289字节，SHA-256 `67e5a26146228678f5275b6e022a3102ad7135d9b41c25d4ad83cb0525028962`。线上为 `/assets/video/foldcastle-spring-67e5a2614622.mp4`；同名JPG为视频真实首帧，SHA-256 `f364e26e862ca08d5d8c3f26e83b7003decef8aca0555b8b26b40295d4702982`。入口及场景模块缓存版本 `20261019-foldcastle-film1`。

补丁 `win/scripts/server/replace-foldcastle-media.py`：`--prepare <站点文本快照> --output <候选目录> --video <MP4> --poster <JPG>` 生成引用候选及摘要清单；服务器 `--deploy <候选目录>` 在既有 `aurora-release.lock` 内核对线上原始摘要、安装载荷并逐项校验公网字节，失败恢复原文本；线上播放验收后执行 `--clean <候选目录>`，重新检查引用、载荷摘要与进程占用，再精确删除旧素材。共更新11项文本文件，仅涉及媒体路径及缓存版本；分类、账号、下载与客户端保持。

候选及线上均通过 `check-foldcastle-media.cjs <候选目录> <临时证据目录> [--live]`：1440/390px游客页面、封面解码、实际播放、92.54秒/720p元数据、45/89/2秒跳转，无页面错误或横向溢出，截图已目检。5项JS语法检查、原视频音视频完整解码及公网完整视频/文本摘要通过。源视频时间戳为可变帧率，空输出验证使用 `-enc_time_base 1:30000 -fps_mode passthrough` 保留其时间基准；未转码。未进行人工全片听音及小屋WebGL播放验收。

已删除当前发布目录 `/var/www/nuxus-homepage/releases/v16-20261014-04-cn/assets/video/` 的 `slapjam-homepage.mp4`（2621622字节）、`slapjam-homepage.webm`（877053字节）和 `slapjam-poster.jpg`（41684字节），合计3540359逻辑字节；删除前当前站点JS/HTML/JSON已无旧引用。历史回退站点和用户原文件保留。任务上传、候选、文本回退副本及原始截图按空间策略在收尾删除，仅保留源码与本记录；需复验时按配方重新生成。

## 启动入口下线（2026-10-15）

已从当前网站 Fold-Castle 卡片移除“打开游戏”链接、空操作容器、私人预览提示及闲置 GAME 地址常量。保留介绍、标签、导航和原视频。仅修改静态展示，不涉及游戏托管站点、账号、网关或客户端。

补丁：`win/scripts/server/remove-foldcastle-launch.py`。持有服务器共用发布锁并核对原片段后写入，写入失败恢复；独立备份 `/var/backups/nuxus-homepage/remove-foldcastle-launch-20261015/`。当前站点 `/var/www/nuxus-homepage/releases/v16-20261014-04-cn`，首页 app 版本 `20261015-no-foldcastle-launch1`。

验证：`node win/scripts/server/check-foldcastle-launch-removed.cjs` 通过。公网首页与版本化模块 HTTP 200，线上模块 JS 语法通过，游戏地址和启动链接已移除，卡片及视频调用保留。未进行实际浏览器视觉或播放验收。

解耦复查通过：移除范围仅限作品渲染模板及其无其他调用者的地址常量；未新增依赖、状态、订阅或资源生命周期。保留网站既有视觉样式，没有新增替代操作或说明文案。
