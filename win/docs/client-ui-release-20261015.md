# 客户端1.0.10界面修复与发布

Light展开模式栏增加头像后，固定菜单/头像列压缩两种模式按钮，旧18px图标及12px文字令Aurora-light名称裁切。仅压缩模式图标至14px、间距至3px、标签至11px，保留完整名称、点击区域、既有菜单及头像空间。模式状态、切换生命周期与账号命令不改变。

MoreFunctionsProbe更新为当前真实菜单，“一键批准”在输入栏；按实际文字变换后的边界检查两种完整名称，不再以过期110px按钮阈值代替文字验收。普通候选菜单、真实鼠标开合、更新HTTP/取消/摘要/大小/版本/松散apphost拒绝及重启失败检查通过；expanded.png已目检完整Aurora-light和Aurora-pro。

解耦复查通过（本次显示/探针直接调用链）：仅XAML内容尺寸调整，不新增状态/事件/资源，不修改ClientUpdates、模式切换或账号模块；工具与恢复内核不变。发布继续使用现有验证/安装助手，用户手动更新。

当前：普通候选验收通过；待正式main提交快照构建、自包含验收与服务器发布。独立缓存`C:/Users/jacky/AppData/Local/Temp/codex-work/aurora/client-ui-release-20261015`，持久候选与证据`win/artifacts/client-updates/1.0.10-ui-release/`。本机现用程序保留。
