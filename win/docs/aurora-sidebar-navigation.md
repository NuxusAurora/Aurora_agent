# Aurora 网页左侧统一导航

2026-10-15 按用户要求，把「管理你的Aurora」及管理员可见的「Aurora后台」从右侧独立栏移入 `#primary-nav`，复用主导航的布局、间距和响应式规则。移除正文右侧220px预留，不改变入口权限和绑定/SSO处理。

复现补丁：`scripts/server/move-aurora-nav-left.py`；已在111.229.103.70的 `cn-current` 执行成功。受保护备份：`/var/backups/nuxus-homepage/aurora-nav-left-20261015`，包含index.html、app.js、style.css和aurora-nav.js/css；补丁在共用发布锁内执行。未重启服务或改账号数据。

公网回读确认新模块挂载左栏、CSS复用和缓存版本更新；公网模块Node语法检查通过，旧右栏定位和正文预留已移除。浏览器工具两次超时，宽窄屏视觉和真实账号跳转未实测。

解耦复查通过（限本次直接调用链）：导航模块保留按钮事件、状态/绑定/SSO及dispose所有权，只替换挂载点和展示样式；登录、请求、凭据、管理员可见条件不变。没有新增请求、计时器或共享状态。
