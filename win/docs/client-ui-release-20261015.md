# 客户端1.0.10界面修复与发布

Light展开模式栏增加头像后，固定菜单/头像列压缩两种模式按钮，旧18px图标及12px文字令Aurora-light名称裁切。仅压缩模式图标至14px、间距至3px、标签至11px，保留完整名称、点击区域、既有菜单及头像空间。模式状态、切换生命周期与账号命令不改变。

MoreFunctionsProbe更新为当前真实菜单，“一键批准”在输入栏；按实际文字变换后的边界检查两种完整名称，不再以过期110px按钮阈值代替文字验收。普通候选菜单、真实鼠标开合、更新HTTP/取消/摘要/大小/版本/松散apphost拒绝及重启失败检查通过；expanded.png已目检完整Aurora-light和Aurora-pro。

解耦复查通过（本次显示/探针直接调用链）：仅XAML内容尺寸调整，不新增状态/事件/资源，不修改ClientUpdates、模式切换或账号模块；工具与恢复内核不变。发布继续使用现有验证/安装助手，用户手动更新。

源码b99db2d已进入并推送main；正式提交干净快照发布的自包含包通过51项菜单/更新、46项连接、25项恢复、23项真实安装助手fixture检查，最终expanded.png已目检完整模式名称。候选与证据`win/artifacts/client-updates/1.0.10-ui-release/`。

服务器固定入口发布成功：1.0.10，资产216753440字节，SHA256 `ad1435ce979852d0a6b0406770dd66b5fe629841beef11f2c60c1f01760118f6`，源码b99db2d。清单`https://nuxusaurora.cn/updates/windows/latest.json`；备份`/var/backups/aurora-updates/aurora-client-update-1-0-10-ui-b99db2d`。回执确认网关业务二进制、Nginx既有配置和网关数据摘要保持。清理成功，保留1.0.10与1.0.9，删除1.0.8。以固定部署命令成功回执完成发布，未额外重复下载或代点真实更新。

本任务未替换或重启本机现用程序，artifacts/app与artifacts/exe摘要保持。正式安装目录摘要变化来自workbook登记的`aurora-formal-install-fe76f0e-01a13aed`并发安装任务；不能将该安装称作本次1.0.10更新验收。用户可在「更多功能→更新」安装1.0.10，真实更新安装待用户操作。本任务独立构建缓存清理，候选、截图和回执保留。
