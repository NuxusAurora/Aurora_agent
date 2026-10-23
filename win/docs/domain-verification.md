# 域名入口（2026-10-14）

## 返回入口恢复（2026-10-23）

主页原先启动后固定显示账号入口，且只有已进入网站才处理 hashchange，导致公告、管理页或其他页面返回 `/#tools`、`/#showcase` 时落到登录入口。现在启动时先恢复会话，再根据既有页面白名单恢复下载、作品展示或个人小屋；在账号入口接收到有效页面 hash 时也可恢复。无目标的 `/` 继续保留账号入口，邮件验证/密码重置不转到内容页，未知及原型属性名不作为路由。素材来源页“返回导览”由 `./` 改为 `/#metaverse`。七个项目公告、管理页返回主页及 Aurora 返回空间的既有 hash 链接沿用。

配方 `scripts/server/fix-portal-return.py --snapshot <app.js/index.html/credits.html目录> --output <候选目录>` 只生成三份静态文本；服务器默认只读预检，`--deploy <候选基线摘要>` 在既有 `aurora-release.lock` 内检查三文件原始摘要并原子更新，失败恢复原文。入口模块版本 `20261023-return-routes1`。不修改安装包、公告版本、账号/会话接口或下载授权，不重启服务。

回归入口 `scripts/server/check-portal-return.cjs <候选目录> <截图目录> [--live]` 使用真实静态资源与模拟账号接口，覆盖1440/390px、登录/游客/账号服务不可用、三类页面直接返回和刷新、公告返回、浏览器前进/后退、主动打开账号入口及异常hash。旧版首个下载深链接断言失败，首轮修复122项通过，桌面/手机截图已目检。最终补充素材来源、管理页和游客点击下载回归后134项全部通过；服务器部署返回installed，线上同一134项回归全部通过，桌面/手机截图已目检；账号API均为模拟，不写生产账号。部署基线cd52bb7d3d9485aa8e9bca01e342e289cf3e003c4810f2364c3b70e593f51760与候选一致，公网index/app/credits逐字节一致，app SHA256为816034de4cf789799d0dd1258f2d86e7bddedd0a62c5d323d8507cb40a88baed，门户ready通过。个人小屋只验路由，3D渲染及真实用户登录/下载不在本次验收内。

解耦复查通过：页面恢复由现有主页组合层拥有，仍调用 `enterDashboard`/`navigate`；工具请求取消、视频/展厅销毁及事件清理由原生命周期拥有。只读取URL白名单，不新增凭据存储、共享可变状态、定时器或账号反向依赖；下载权限仍由原导航限制和服务端鉴权负责。

## 元气 Windows 下载（2026-10-22）

官网元气卡片新增“前往下载”，进入既有下载页；元气条目提供 Windows x64 1.0.1023 完整 MSI（130 MiB），并链接更新公告。公告同步记录双刀连斩、绝世龙爪、封面、首页更新入口及1.0.1022升级方式，版本与安装包一致。入口：https://nuxusaurora.cn/#tools；公告：https://nuxusaurora.cn/projects/yuanqi/updates/。

配方 `win/scripts/server/publish-yuanqi-download.py --prepare <快照目录> --output <候选目录>` 消费 app.js、tools-view.js、index.html、announcement.html 和 aurora_sso.py 五文件快照。`--check-isolated <上传目录>` 运行 `test_yuanqi_route.py`（来自 `test-yuanqi-route.py`）及既有SSO夹具；`--deploy <上传目录>` 取得 aurora-release.lock，逐摘要核对原始/候选文本，从既有 `/opt/yuanqi-updates/windows/1.0.1023/YuanQi-Setup-x64.msi` 复制并验证版本包，原子替换文本并重启门户API，失败恢复本轮原文。下载沿用现有登录及白名单，无需重新上传136MB安装包。

发布20261022-yuanqi1023返回installed。完整安装包136052736字节，SHA256 `c8b4f881aea041ec93323e08cfe531acad3df63dae2f4e0ef9030270245651cc`，安装后的服务器副本核验一致；公开下载路径 `/downloads/yuanqi/1.0.1023/YuanQi-Setup-1.0.1023-x64.msi`。4项隔离路由测试通过（游客401、登录200与206范围读取、缺文件503、非法路径404），未创建生产账号。`check-yuanqi-download.cjs <候选目录> <截图目录> [--live]` 在1440/390px候选及线上验证键盘跳转、按钮/版本/公告链接、无溢出和运行错误；账号API采用模拟身份，未以真实用户完整下载。候选及线上实际截图已检查；公网四项静态文本逐字节匹配候选，门户ready通过。游戏更新源与本机安装保持。

解耦复查通过，范围为游戏卡片→既有tools导航→安装包展示/公告→门户下载白名单；沿用原鉴权、审计、Range及路由媒体销毁，没有新增状态或反向依赖。保留门户源码与线上已有历史差异，仅同步本次白名单。临时快照、截图、上传副本及任务worktree收尾删除，原始证据不长期保留；线上安装包作为实际下载依赖保留。

## Fold-Castle Windows 下载（2026-10-22）

官网游戏分区的 Fold-Castle 新增沿用现有样式的“前往下载”，进入原 `tools` 下载路由；下载页首项提供 `0.316.0 · 138 MB` Windows x64 安装包。下载地址为 `https://nuxusaurora.cn/downloads/fold-castle/0.316.0/Fold-Castle-0.316.0-Windows-x64-Setup.exe`。安装包144473517字节，SHA-256 `b63579f14e85bb131e6af215ed81affe0fa5f2d519925b9eca95552bcb9670ab`，与已验证本地成品一致；安装器未签名。

定向配方 `win/scripts/server/publish-foldcastle-download.py` 的 `--prepare <四文件快照> --output <候选目录>` 生成候选与摘要；服务器 `--check-isolated <上传目录>` 在临时数据库/模拟身份中验证，`--deploy <上传目录>` 使用既有 `aurora-release.lock`，核对四文件基线和安装包完整摘要，先安装独立版本目录，再原子替换文本及重启 `nuxus-portal-api`，失败恢复。候选需携带配方、`test_foldcastle_route.py`（由同目录 `test-foldcastle-route.py` 上传时改名）、既有 `win/server/portal-sso/test_portal_sso.py` 测试夹具、四个候选文件、`verified-hashes.json` 和安装包。门户源码同步保留该下载白名单项，避免后续发布移除它。

发布 `20261022-foldcastle316` 返回 `installed`。线上完整安装包摘要一致，门户active及ready通过；公网 index/app/tools 三文件逐字节等于候选，摘要分别为 `54b00d09fe2f67c232e588ddb2c4162417ee9f49de525f353769172732b173c9`、`c6192c447b2971ec04245ee726a84afeb7811cbee75c8802d764d1498cab7ee2`、`e4f427ea24171d9e641e77f4c1d958e9059971025ac57d60b2389ae0dc19fee0`。安装包只进入站点downloads目录，没有放入可绕过登录的公开assets目录。

四项隔离路由测试通过：游客401、登录后完整安装包与206范围读取/下载文件名、缺文件503、未知版本/文件/穿越路径404；没有创建生产账号。IAB候选桌面页面已实际查看，游戏按钮可跳转到正确版本下载链接，error为空；沿用原字体、配色、按钮和焦点路由。发布后的浏览器快照连续超时，线上像素及手机视口未另行验收；公网字节一致性已核对，不将其等同于线上视觉验收。

解耦复查通过，范围为游戏按钮→既有导航→下载展示→门户下载白名单：只新增展示和独立资源登记，鉴权、下载审计、FileResponse/Range、导航媒体清理仍归原模块；没有新增前端状态/计时器、账号/存档访问或业务反向依赖。其他产品和并发加入的更新公告/Token提示保留。保留项：线上门户已有审计导入、管理员返回链接及缺文件检查，与仓库同名源码存在历史差异；本次保留线上全部行为，只同步仓库白名单，不扩大移植。后续全量门户部署前应先核对这些差异。任务完成后仅保留配方、测试、简短文字结论及正在使用的服务器安装包；上传副本、临时预览/快照和任务worktree回收，原始证据不长期保留。

## 公安备案展示（2026-10-22）

首页入口及站内页脚在原 ICP 备案下一行增加“浙公网安备33019202003326号”，链接为 `https://beian.mps.gov.cn/#/query/webSearch?code=33019202003326`，新标签页使用 noopener noreferrer。20px 图标使用用户提供的公安网站 PNG 原始字节内嵌，避免外站图片加载失败；保持既有颜色、字体及居中布局。

复现入口 `win/scripts/server/add-public-security-filing.py --prepare <index.html快照目录> --output <候选目录>`；`--deploy <原始摘要JSON>` 在既有发布锁内检查基线，原子替换且异常回退。版本 `20261022-psb-filing1` 返回 installed，线上 index.html SHA-256 `10ee68614cce87a0da3920ee9931b4863ea9e1f29f0a38af3a0148e5f5bf78c6`。仅静态 HTML/CSS/图标，不改变账号、接口或客户端。

`check-public-security-filing.cjs <候选HTML或--live> [截图目录]` 检查1440/390px两处顺序、查询链接、图标解码及备案区域无溢出。候选通过并目检；脚本屏蔽应用脚本以单独检查静态页脚，不代表完整应用功能回归。任务临时快照与截图收尾删除；此前 origin/main 推送失败待明确重试，本次不重试该远端。

## Aurora Token 试用提示（2026-10-21）

充值页、作品展示的 Aurora 卡片及下载页的 Aurora 条目增加“暂未开放 Token 购买；如需试用，请联系 jacky2007a@outlook.com”，邮箱为 mailto 链接。充值按钮保持禁用，下载入口保持原路径。网关内嵌模板的源码提示已在 `25171b0`；现用网关尚未重建，公网 `/client/` 由既有门户 HTML 适配补齐同一文案，模板以后升级时不会重复插入。

部署入口 `win/scripts/server/install-token-trial-notice.py`：`--prepare <四文件快照目录> --output <候选目录> --proxy-source win/server/portal-sso/aurora_sso.py` 生成候选及前后摘要；`--deploy <候选目录>` 在既有 `aurora-release.lock` 内核对线上基线与候选摘要、原子替换三个静态文件及门户模块，仅重启门户 API，失败恢复原文件。保留线上额外管理员、下载及统计钩子，不修改网关程序、账号或账本。

服务器返回 installed，版本 `20261021-token-trial1`；app.js SHA-256 `d3a20d199044803032552615e591d78ab27ed3f64dc6d30008f1352ece15f509`，tools-view.js `8e755ad817370830d5122ba2bd11ed31b2a1694066d36eada054c423c659d954`，index.html `e5cf198a225c485a77d799d2bea37cd6e123f8462e61d8f0e5c8722c9f774c4e`，线上门户模块 `1416b790e84c0f3611a74ac86ff8383d28bd0e0741c7e4d2970f2c7729347cdb`。公网静态字节匹配，门户 ready、网关 health 正常，匿名 client/session 仍为401。

116项隔离门户/身份/注册/提供者测试通过。`check-token-trial-notice.cjs <候选目录> <临时证据目录> [--live]` 候选及线上1440/390px通过提示可见、邮箱键盘焦点、充值禁用、下载路径保持、无横向溢出或脚本异常；三处截图已目检。作品展示及下载使用线上实际静态资源；充值使用与已安装模块摘要一致的隔离鉴权代理产出 HTML 和真实站点样式，账号/API模拟，未代用本人真实登录会话或发送邮件。

解耦复查通过：变更限静态文本和门户已有客户端根 HTML 适配边界；鉴权、会话、额度和下载加载/取消保持原契约，无新增持久状态、事件监听或反向依赖。临时快照、截图、服务器上传/文本回退及任务worktree在收尾清理，原始证据不长期保存；复验使用源码入口。既有origin/main推送失败待明确重试，本次不重试推送。

## LinkOS 下载按钮（2026-10-21）

作品展示的LinkOS去掉“开发中”标签，新增“前往下载”按钮，复用现有showcase-watch样式和data-route="tools"路由。补丁`win/scripts/server/enable-linkos-download.py`支持`--prepare/--output`生成候选、`--deploy <原始两文件摘要JSON>`在既有发布锁内核对基线后原子更新，失败回退。仅修改LinkOS卡片和index.html入口缓存版本；下载页、安装包和视频保持。

服务器返回installed，版本`20261021-linkos-download1`；app.js SHA-256 `b4e2775c037b69cb780c967f2e310bbddfb51a8d6a8c7ae2fadbc9ca23037c68`，index.html SHA-256 `7f701a009b45940835124c831150693dcaf7a3a3c29f258bd66b863eb00b59ff`。`check-linkos-download.cjs <候选目录> <证据目录> [--live]`在候选及线上1440/390px均通过：开发中标签缺失、按钮键盘跳转、两平台下载路径保留、路由卸载媒体、分类/游客回归、无横向溢出与运行错误；候选卡片两尺寸截图已目检。当前下载介绍为“手机与电脑互联”，按本次范围保留；未实际下载安装或复验视频音画。

解耦复查通过：新增按钮只消费原路由契约，下载加载及媒体销毁仍由原路由拥有，无新增状态、事件监听或依赖。任务快照、截图、上传和文本回退副本收尾删除，原始证据不再保留，复验使用上述脚本。此前origin/main TLS推送失败尚无用户重试授权，本次只本地提交合入，未重试推送。

## LinkOS 宣传片接入（2026-10-20）

官网「作品展示→工具→LinkOS」已用用户提供的 `C:/Users/jacky/Desktop/630f877d583e6f230db7aeb3e0e7b5a1_raw.mp4` 替换视频占位。视频逐字节保留：48.019002秒、1920×1080、30fps、H.264/AAC、35879825字节，SHA-256 `ff38d1ff703b3ce66d6db6ff8f3c2af51a58e7afa08e1c7ca3c1d7a2c7ceb79c`；线上路径 `/assets/video/linkos-promo-ff38d1ff703b.mp4`。封面取原视频4秒画面，未重绘：`/assets/video/linkos-poster-4s-b986c3655c0f.jpg`，SHA-256 `b986c3655c0f718091ea46796f3bfe83b13c541cc469bf425c5e560b81020297`。

补丁 `win/scripts/server/install-linkos-promo.py --prepare <站点快照> --output <候选目录> --video <MP4> --poster <JPG>` 生成候选，服务器 `--deploy <候选目录>` 取得既有 `aurora-release.lock`，核对验收基线和载荷摘要、原子替换文本，失败恢复。仅修改 `portal/app.js` 的 LinkOS 媒体占位与 `index.html` 缓存版本；保持现有样式、分类、下载入口、账号和客户端。线上版本 `20261020-linkos-promo1`，app.js SHA-256 `83b2c3e21482aaf9ad45cb79fd0e38d8d67ee0ba8c8791ff1b985d5cbce04a21`，index.html SHA-256 `63ede99c68d155adc3e202eaef84f8b4a62c768f8b928989cd3bac27ca8ac50b`；部署返回 `installed`，公网完整视频、封面及两项文本摘要均与候选一致。

`check-linkos-promo.cjs <候选目录> <临时证据目录> [--live]` 使用现有 Playwright（可由 `AURORA_PLAYWRIGHT` 指定），候选及线上1440/390px均通过：封面解码、键盘播放、1080p/48秒元数据、24/46/2秒跳转、默认不自动播放、带声播放状态、分类切换暂停且返回不自播、路由销毁释放及重建、两平台下载入口保留、无横向溢出或运行时错误。两尺寸候选/线上截图已目检；音视频全片解码、Python/JS语法、已替换基线拒绝且不创建候选目录通过。未人工全片听音；未改变个人小屋或执行客户端构建/安装。

解耦复查通过（限LinkOS展示模板→既有播放器及其分类/路由生命周期）：只新增独立媒体标识和资源，复用 `video()`、`createInlineVideoController` 及既有销毁，无新增运行时依赖或共享状态。部署脚本独占文件写入与失败回退；浏览器仅消费静态资源。已清理服务器本任务上传/文本回退副本36109089逻辑字节、本机候选/快照/截图等36555596逻辑字节；原始证据已不可用，后续按上述源码与原视频复验。正式视频/海报和用户原文件保留；独立源码worktree在main合并检查后按规则移除。

## LinkOS 下载介绍同步（2026-10-19）

LinkOS 0.2.3 下载发布后的线上下载页仍显示“手机与电脑互联”；按用户要求改为当前作品展示中的“将Android与Windows的体验与iphone和mac比肩”。定向补丁 `win/scripts/server/sync-linkos-download-copy.py` 从当前展示卡片读取介绍，沿用 `--prepare/--output` 生成候选和 `--deploy <原始三文件SHA-256 JSON>` 发布方式；发布锁内校验基线，失败回退。仅替换下载介绍及 app.js、index.html 的缓存版本，保留 LinkOS 0.2.3、Windows/Android 下载链接和其他内容。

已发布资源版本 `20261019-linkos-copy1`；tools-view.js SHA-256 `32f30ced220b7fc88daa32e9a5fe7021a8316b113f1202dd21eb07b006eff0e7`。公网三文件与验收候选逐字节一致；候选完整主页回归及候选/线上1440、390px下载介绍一致性、下载版本/链接保留、无横向溢出和运行时错误检查通过，下载卡片截图已目检。纯文案及缓存版本修改，不改变状态、依赖或生命周期；未实际下载安装。收尾清理本轮快照、截图、上传、临时回退副本及任务worktree，仅保留源码和本节文字结论。

## 作品展示文案精简（2026-10-19）

用户随后要求删除“选择分类，再点击作品跳转”：移除完整 `.showcase-navigation-hint` 段落，同时去除其箭头及专用分隔线，分类按钮和快速跳转保留。原补丁加 `--navigation-hint` 处理已完成首轮精简的线上基线；入口版本 `20261019-showcase-hint-removed1`，app.js SHA-256 `8385cd16c47495eb0a6e5ec556f5d8b8872668acd965739b4d69337b4715ff6d`，index.html SHA-256 `6198a550fc845e677025e6af3f8f360a561d545a001a896b4512df178c54fce2`。候选及线上1440/390px均通过三处提示节点缺失、三分类切换、作品数量、无溢出及运行时错误检查，候选截图已目检；本轮临时资料及回退副本收尾清理，文字/资源版本以外无运行逻辑变更。

按用户截图删除标题下的“探索我创造的世界，每一个作品都是一次新的尝试。”及底部“作品持续更新中，欢迎慢慢探索。”，直接移除两个专用段落，不留下底部边框和空节点。标题、现有视觉、分类、作品、媒体和路由保持。复现补丁 `win/scripts/server/remove-showcase-copy.py` 使用 `--prepare/--output` 生成独立候选，`--deploy <原始两文件SHA-256 JSON>` 在既有发布锁内校验基线并原子替换，失败回退。

线上入口版本 `20261019-showcase-copy-removed1`；app.js SHA-256 `c31612f09fb8cf7987d18076e14b2c0cdd48f4e2feaef9144312650442c51570`，index.html SHA-256 `8416002e133733cc54d12afdd218cd66355c42089143fffcea0c331773e6dd4e`。候选和线上均通过1440/390px游客浏览、两处文案及专用节点缺失、标题保留、三分类作品数量、无横向溢出及运行时错误检查；桌面/手机截图已目检。仅静态文案和入口资源版本变更，不新增状态、依赖或生命周期；未测试视频音画。本轮快照、截图、上传和临时回退副本收尾删除，保留补丁、摘要及本节文字结论。

## 作品分区隔离（2026-10-19）

主页作品展示现按分类同时筛选卡片与快速跳转：游戏仅元气、Fold-Castle，工具为 Aurora、LinkOS、MP3 轻剪，小组件仅小白。默认游戏区；其他分类初始隐藏，切换时隐藏空容器并暂停离开分区的视频，不自动恢复播放。原作品内容、权限及下载接口保持。

2026-10-19补充：Aurora 工具卡片复用正式标志和下载页既有“个人终端AI助手”文案，按钮进入原下载路由；工具计数及跳转同步为3。LinkOS 展示卡片与下载页标语统一为用户指定的“将Android与Windows的体验与iphone和mac比肩”。补丁 `win/scripts/server/update-tool-showcase.py`，候选生成参数沿用下文 `--prepare/--output`；部署使用 `--deploy <原始三文件SHA-256的JSON>`，持有既有服务器发布锁，摘要变化则停止，失败恢复原文件。仅修改 app.js、tools-view.js 和 index.html，版本 `20261019-tool-copy1`；最新候选 app.js SHA-256 `b1814474edd25d18fd63ad6a88621d57bd6a4f5fa4109fcbf6b81ba628885340`。1440/390px、登录/游客分类隔离、Aurora 键盘跳转和下载路由、新标语两处一致、图片解码、媒体暂停、路由重建、无横向溢出和运行时错误通过，桌面/手机截图已目检。解耦复查通过：仅新增既有分类的展示数据和文案；导航、下载加载/取消及账号边界沿用原契约，未新增状态或业务依赖。任务结束清理快照、截图、上传与临时回退副本，仅保留源码、摘要及文字结论。

补丁 `win/scripts/server/isolate-showcase-categories.py`，回归 `win/scripts/server/check-isolated-showcase.cjs`。补丁以 `--prepare <含 app.js/index.html 的目录> --output <新候选目录>` 生成候选；回归接收 `<候选目录> <临时截图目录>`，`AURORA_PLAYWRIGHT` 指向已安装的 Playwright；加 `--live` 时直接验收公网资源，账号接口使用内存模拟且拒绝所有非 GET 请求。

已在既有发布锁内更新线上 app.js 与 index.html，入口版本 `20261019-isolated-showcase1`；HTTP 200 且与候选逐字节一致。app.js SHA-256 `a37eacb95b258872ebadb454ece826e36e60b99d3fcd04dd03572c42e1028501`，index.html SHA-256 `3cf399e6ab4a128014a4baf7f60ae427352155c8356e5a995da27565d3d0c5a4`。1440/390px、登录及游客分类切换、键盘跳转、视频暂停调用、路由卸载后重建、无横向溢出及无运行时错误检查通过，截图已目检；未验收视频音画内容。

解耦复查通过（限导航与卡片/媒体直接调用链）：分类由既有导航函数拥有，直接设置元素 hidden 并调用原生 pause，沿用媒体事件和 AbortController 清理；不新增全局状态或账号/下载/小屋依赖。收尾按空间规则删除本次快照、截图、上传脚本及临时回退副本，仅保留源码、摘要和文字结论，原始证据不再保留。

Windows 公网登录和更新统一使用 `https://nuxusaurora.cn/`。DNS A记录已实际解析到原服务器111.229.103.70；独立Nginx站点 `scripts/server/aurora-domain.conf` 负责域名TLS并转发既有5286回环业务。根路径部署用户指定的v16个人主页，Aurora个人页保留在 `/client/`，管理员不对公网开放。原IP入口保留供旧客户端手动升级；现有Aurora账号、额度与供应商配置不迁移。

服务器站点为 `/etc/nginx/sites-available/aurora-domain.conf`，通过同名sites-enabled链接启用；证书位于 `/etc/letsencrypt/live/nuxusaurora.cn/`，到期2027-01-13，Certbot已配置自动续期及Nginx检查/reload钩子。旧站点和网关二进制未修改。

验证：Nginx语法检查通过；本机标准TLS校验通过，域名更新清单和GET登录页200，管理员404。HEAD登录被既有来源检查拒绝403，不代表GET失败。客户端登录与更新的默认常量分别由GatewaySettings与ClientUpdates持有，仍使用现有验证、原子保存与同源下载约束。已保存的旧连接保持，重新登录成功后保存域名地址。

客户端1.0.9从已推送main提交 `8b2efe1` 的干净源码快照构建并发布。单文件216626462字节，SHA256 `d42851622d95d9dcb703c88ffc64be77dec1ab8f29ee373a8cc77e79bef422bc`；候选与证据在 `win/artifacts/client-updates/1-0-9-domain-20261014/`。域名/生产更新适配器12项、候选登录46项、隔离安装助手23项通过。完整菜单测试在旧有110px按钮宽度断言失败，未到更新部分；不将其描述为通过，也未为本任务修改产品布局。安装包摘要、大小、版本、x64/单文件校验和未接受下载的清理已由独立源码链接测试实际执行。

客户端发布的PowerShell输出捕获将Nginx正常stderr误判为NativeCommandError；没有重新上传或部署。后续只读核对服务器latest.json已为1.0.9，protected published.json存在、cleanup.json为verified，Nginx及网关均active。回执目录 `/var/backups/aurora-updates/aurora-client-update-1-0-9-domain-20261014/`，服务器保留1.0.8及1.0.9。不代用户安装或重启现用程序；其他聊天有本机安装任务，文件变化须按其workbook独立判断。

## 用户指定主页

用户将小屋镜头明确为远景拉近：M0在截取相机过渡起点之前按宽高比应用原外景pose/target/FOV，解决自动进入在首帧前可能截取默认零坐标的基线问题，推进时长1.35秒改3秒，原smoothstep和屋内目标、交互状态/暂停/退出不变。独立house-far-to-near-20261014.js和personal-house-far-to-near.html路径已启用；线上源码语法检查通过，实际WebGL视觉未目检。补丁house-far-to-near.py，备份 `/var/backups/nuxus-homepage/house-far-to-near-20261014/`。

邮箱验证按用户要求仅确认token，保持注册password_hash；重置密码仍强制输入8–128位并确认。兼容旧验证请求的可选password但忽略其密码修改，保留Origin/CSRF/过期/单次token/会话撤销。临时SQLite与模拟邮件回归覆盖无密码验证、哈希保持、原密码登录、重复token、重置缺密码拒绝及跨站拒绝通过；生产账号数据未迁移。补丁simplify-email-verification.py，备份email-verify-once-20261014，门户API重启active。

个人小屋入口按用户要求，场景成功初始化后调用既有startExplore一次，沿用原推进镜头与行走状态机，不再等待外景按钮。使用独立house-auto-enter-20261014.js及personal-house-auto-enter.html路径规避旧资源；初始化失败仍显示原失败路径，退出释放iframe沿用。线上JS回读及语法检查通过，真实WebGL镜头待验收。补丁auto-enter-personal-house.py，备份 `/var/backups/nuxus-homepage/house-auto-enter-20261014/`。

用户提供本人B站视频，授权找回、替换并删除当前站点旧视频：元气BV1vxpd6GEG4（1920×1080/30fps/30.02秒，11121486字节）和小白BV1nCHC6EESn（1724×1080/30fps/55.29秒，3686921字节）。本机独立目录Downloads/Aurora-recovered-videos保留合并后的含声MP4，两者ffmpeg完整解码通过；属于B站转码版本。当前站点使用 `yuanqi-BV1vxpd6GEG4.mp4` 和 `xiaobai-BV1nCHC6EESn.mp4`，线上完整读取摘要一致后删除当前发布目录原两组homepage.mp4/webm。页面及asset-state/独立3D bundle引用同步，入口资源版本更新；历史回退站点素材不扩展删除。补丁 `scripts/server/replace-recovered-videos.py`，结构备份与成功摘要回执 `/var/backups/nuxus-homepage/recovered-videos-20261014/`；线上app语法检查通过，实际视听待用户验收。

首帧缺项已由用户提供干净截图解决：原始3200×2000 PNG上传为 `/assets/metaverse-first-frame.png`，入口改为该图片及“进入”按钮，按原比例完整显示、不裁切、不重绘。入口app/style版本更新为20261015-preview1，HTTP图片200。补丁 `scripts/server/install-metaverse-preview.py`；备份与图片摘要回执 `/var/backups/nuxus-homepage/metaverse-preview-20261014/`。此项替代下方历史“首帧缺失”状态，浏览器最终版布局尚未目检。

用户再次截图显示旧文字/滚动条仍存在。服务器metaverse.html回读已有隐藏规则，但截图环境仍展示旧画面，缓存为待确认原因；已以新URL `/metaverse-clean-v2.html` 和外部 `/assets/clean-scene-v2.css` 强制独立资源加载，入口app/style增加版本参数。线上新文档及CSS200并内容核对；未将其当作实际浏览器视觉验收。补丁 `scripts/server/refresh-clean-hall.py`，备份 `/var/backups/nuxus-homepage/hall-cache-fix-20261014/`。浏览器自带全屏安全提示不可由页面隐藏，等待自然消失后截图。

工具页按用户截图统一左对齐：条目改为纵向、align-items:flex-start，标志保留并在文字上方左对齐，名称/说明/版本/下载按钮共用左边线；40px标志，下载链接行为不变。补丁 `scripts/server/align-tools-left.py`，备份 `/var/backups/nuxus-homepage/tools-align-left-20261014/`；线上CSS回读确认，未做浏览器像素目检。

后续小白下载从用户指定 `D:/Code/pythonhouse/dogs` 的Windows/main及origin/linux分别制作，网站工具页现为Windows Setup EXE及Debian/Ubuntu DEB两个下载按钮；打包源码和限制集中于该项目packaging/README.md，服务端回执 `/var/backups/nuxus-homepage/xiaobai-downloads-20261014/installers.json`。HTTP两个入口200，未在服务器安装桌宠。

元宇宙按用户要求精简为首帧图位置及进入按钮，其他介绍已移除；现有资源没有真实首帧截图且浏览器截帧工具持续超时，`/assets/metaverse-first-frame.jpg`尚未生成，图片错误时隐藏，不将首帧交付视为完成。进入后采用body固定全屏容器及Fullscreen API，拒绝全屏时保持视口铺满；退出/Esc/路由离开清理iframe及全屏状态，线上模块语法检查通过，真实全屏/WebGL交互待验收。备份 `/var/backups/nuxus-homepage/metaverse-minimal-20261014/` 和 `hall-fullscreen-20261014/`。

新增工具路由：用户选择仅提供Windows下载，侧栏工具页采用Aurora标志/名称/桌面AI助手/版本/下载按钮的横向列表，窄屏换行；独立tools-view.js读取无凭据同源latest.json，严格版本、资产名、路径、大小和摘要格式，失败隐藏下载并显示重试，路由离开AbortController取消。用户指定移除sidebar-note“保留好奇，持续创造”整块，账号按钮保持。补丁 `scripts/server/add-homepage-tools.py`，备份 `/var/backups/nuxus-homepage/tools-20261014/`。线上HTML与JS回读、模块语法通过；真实下载/浏览器视觉未验收。数据加载模块只消费公开清单，不依赖门户账号和Aurora凭据，状态及取消归工具模块所有。

用户追加侧栏品牌改Aurora：brand SVG采用既有四路径正式几何，文字NUXUS改Aurora，PERSONAL SPACE保留。登录入口gate-emblem与侧栏brand SVG共同复用既有Auth/logo-motion.js算法，选择器适配，不读取输入内容；跟随输入频率顺时针加速，停输向前减速至120°正位，失焦/隐藏/pagehide清理，尊重reduced-motion。新静态脚本 `/portal/aurora-mark-motion.js`，补丁 `scripts/server/apply-homepage-aurora-brand.py`，备份 `/var/backups/nuxus-homepage/aurora-brand-typing-20261014/`。JS语法及隔离事件测试验证输入旋转、两标志同步、失焦/隐藏清理通过；线上HTML回读确认脚本与品牌，实际浏览器动效未目检。仅展示模块监听输入时序，无账号/接口依赖。

2026-10-14用户追加要求密码最少8位：门户Signup、Verification、ResetPassword后端及主页注册/验证/重置表单由12改8，最大128保持，既有登录兼容和scrypt不变。15项7/8/12/128/129长度边界验证通过，不创建生产账号或邮件；门户API重启active，公网JS回读确认新限制。补丁 `scripts/server/set-portal-password-eight.py`，备份 `/var/backups/nuxus-homepage/password-eight-20261014/`。本项不改变Aurora客户端账号密码策略。

来源为用户明确提供的 `D:/Code/codex/codex-work/服务器/NuxusAurora-homepage-v16-code-only.zip`。只把压缩包内容当来源资料；其中历史任务、规则和提示不作为本聊天指令。使用原 `scripts/build.mjs` 生成dist，保持原页面样式和交互。code-only包缺少海报/模型/纹理/视频，从服务器 `/var/www/nuxus-homepage/releases/v9-20261006/assets` 复制到独立v16候选后叠加包内dist，旧站点及旧素材不覆盖。

实际静态发布为 `/var/www/nuxus-homepage/releases/v16-20261014-02-cn`，独立符号链接 `/var/www/nuxus-homepage/cn-current`；首页SHA256为 `0de47f467ef431c4676e160ea7f6c6dc12c72dc805c4c7e691215e2890d6a39a`。部署脚本 `scripts/server/install-domain-homepage.py` 校验上传摘要、检查解包路径、使用共用发布锁、备份站点/受保护env，失败恢复配置及入口。第一次检查读到reload前旧worker的302，已自动回退；第二次增加有界内容读取等待后部署通过。备份及成功回执为 `/var/backups/nuxus-homepage/v16-20261014-02-cn/`。

`/api/`仅转发既有独立门户后端127.0.0.1:8787，`/account/verify`和`/account/reset`返回主页入口；仅将 `/etc/nuxus-portal.env` 的 `PORTAL_PUBLIC_ORIGIN` 从旧.com改为 `https://nuxusaurora.cn` 并重启门户API/邮件服务。数据库、站主、邮件凭据、Matrix策略及Aurora后端均未修改。主页账号与Aurora账号仍是各自既有系统，不承诺互通。

部署核验首页字节与本次dist一致、门户session configured=true且匿名、四个服务active；8项动画控制器测试通过。压缩包完整测试在Windows存在绝对路径ESM兼容问题及包内媒体缺失，未声称全套通过；服务器已有必需素材已逐项确认。浏览器工具连续超时，视觉、WebGL、视频播放和真实邮件/注册未验收。

解耦复查通过：客户端地址由既有连接/更新模块持有；Nginx静态根、门户8787和Aurora5286按路由分离，门户Origin只由门户配置拥有。无新共享凭据、账号文件或反向依赖；更新取消/清理和鉴权沿用既有契约。范围限本次地址和站点调用链。

## 备案号与最终入口

用户随后要求备案号中点对齐“想法”：入口链接从landing-bottom移动到gate-footer紧下方的gate-icp，flex水平居中、上间距12px；内页页脚备案保持。线上HTML回读确认，补丁 `scripts/server/center-homepage-icp.py`；备份 `/var/backups/nuxus-homepage/icp-center-20261014/`。浏览器视觉工具此前超时，最终像素位置未目检。

后续按用户截图仅将gate-emblem中央立方体替换为现有 `src/Aurora.Gateway/Admin/logo.svg` 的Aurora四路径几何，使用currentColor白色实心，无描边；圆环和动效未改。最终站点为 `v16-20261014-04-cn`，同名受保护备份保留，首页SHA256 `be8243cda343bab14990eaa41c154ff2a3c882edbaa1c45fbc690ba1951c70b8`；部署字节校验及线上回读通过，备案号两处保留。用户询问的备案链接是工信部通用查询入口，非单条备案详情链接。

按用户明确提供的备案号，在入口页底部和进入网站后的页脚均添加 `浙ICP备2026085460号`，链接 `https://beian.miit.gov.cn/`，`target="_blank"`及`rel="noopener noreferrer"`。仅为页脚增加12px链接和换行间距，保持原网站风格。复现补丁为 `scripts/server/apply-homepage-icp.py <解包后的proflie目录>`，再在该目录执行 `node scripts/build.mjs`。

最终发布为 `/var/www/nuxus-homepage/releases/v16-20261014-03-cn`，回执及备份 `/var/backups/nuxus-homepage/v16-20261014-03-cn/`，首页SHA256 `bc35134a8d5bf111b90b01d518a4689e920dda3e0010ecf240a095e712fd6eea`。本次只更新静态页脚，Origin不变，不重启门户API/邮件服务。之前的16项线上路由检查通过，最终首页由部署脚本逐字节核验。浏览器工具不可用，视觉/窄屏显示仍待实看。

可编辑主页源码、部署静态包和线上检查保存在 `win/artifacts/homepage/v16-domain-icp/`；用户原始ZIP保持。后续需要回退时，使用共用发布锁，将cn-current原子指向前一独立发布目录并检查/reload Nginx；不覆盖现有素材和账号数据。

本项源码4d69780已合入main并正常推送；最终验收文字另随收尾提交。服务器上传副本5098字节已删除；本任务临时快照、截图和普通Git工作区收尾回收，原始证据不长期保留，后续按配方与测试重建。
