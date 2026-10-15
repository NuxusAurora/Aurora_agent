# 网站登录面板收合

2026-10-15 欢迎区高度：`compact-welcome-height.py` 将 `.gate .gate-heading` 上下内边距统一为14px（原桌面27/23px、窄屏23px），收近上下横线；保留两行字号、行间距、自然字距和账号行为。样式缓存版本 `20261015-welcome-height1`；备份 `/var/backups/nuxus-homepage/welcome-height-20261015`。公网回读验证，实际视觉待确认。

2026-10-15 欢迎语字距：`tighten-welcome-spacing.py` 将 `#gate-title` 和 `#gate-welcome-en` 的 letter-spacing 设为 normal，并清除标题原有字距补偿 padding-left；字号、布局及登录行为保持。已部署并从公网回读核对，样式版本为 `20261015-welcome-spacing1`，备份 `/var/backups/nuxus-homepage/welcome-spacing-20261015`。浏览器预览超时，改后视觉待确认。

2026-10-15：主站登录成功后先收合旧面板，到零高度后同步中英文欢迎语及账号内容，再复用原展开动画。初次检查会话和其他页面入口沿用原行为。登录成功即清空旧密码表单。

- 部署脚本：`win/scripts/server/login-refold.py`；目标为服务器`/var/www/nuxus-homepage/cn-current`。
- 备份：`/var/backups/nuxus-homepage/login-refold-20261015`，包含原index.html、app.js、gate-reveal.js。
- 缓存版本：app.js与gate-reveal.js均`20261015-refold1`。
- 验证：候选和线上实际模块通过JavaScript语法、收合到零后更新、重开高度、聚焦、隐藏暂停/恢复、旧回调取消、减少动态和destroy清理检查。命令：`node win/scripts/server/check-login-refold.mjs <gate-reveal.mjs绝对路径>`。
- 解耦复查通过：动画状态、帧、更新回调及取消属于既有createGateReveal；submitAuth仅在登录成功后调用replaceContent。close/destroy取消未执行更新；无新增事件订阅或账号接口改动。
- 限制：未使用真实账号登录，未完成浏览器视觉验收；浏览器工具此前持续超时。

登录后默认边框修订：`fix-gate-focus-outline.py`仅对`#main.gate:focus`及`#gate-title:focus`隐藏outline，保留动画聚焦和交互控件focus-visible。线上HTML样式版本`20261015-gate-focus1`和CSS规则核对通过，视觉待确认。备份位于`/var/backups/nuxus-homepage/gate-focus-20261015`。

退出登录：`logout-refold.py`将成功退出后的立即刷新改为复用replaceContent，收合后更新双语欢迎及登录表单。动画控制器未修改，退出失败保持原账号内容并显示错误；不新增计时器或监听，解耦复查通过。线上JS语法及隔离执行退出成功的收合/更新顺序、退出失败无动画和按钮恢复检查通过；app版本`20261015-logout-refold1`。备份`/var/backups/nuxus-homepage/logout-refold-20261015`。真实账号交互与视觉待验收。
