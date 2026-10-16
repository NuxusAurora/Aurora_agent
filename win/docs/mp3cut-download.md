# MP3 轻剪主页下载

2026-10-15（America/Los_Angeles）已部署至 Aurora 空间下载页。来源只读目录为 `C:/Users/jacky/Documents/ChatGPT/New project 13/release/MP3Cut-portable/MP3Cut`，完整保留程序、运行依赖、使用说明及许可证，共289个文件。

- 入口：`https://nuxusaurora.cn/#tools`，沿用现有登录要求。
- 下载：`/downloads/mp3cut/20261015/MP3Cut-Windows-x64-portable.zip`。
- 载荷：137147204字节；SHA256 `63b19c51361cd359eb614c0522687814377aecbeaee8a0f1cb640b1c0a204c72`。
- 发布脚本：`win/scripts/server/add-mp3cut-download.py <上传目录> <SHA256>`，随后 `enable-mp3cut-download.py` 扩展门户既有白名单并重启门户API；均使用发布锁，首次执行使用，不重复运行。
- 服务器备份及载荷回执：`/var/backups/nuxus-homepage/mp3cut-20261015`。

验证：完整ZIP每个文件与来源摘要一致；服务器再次校验ZIP摘要及CRC。线上模块含新条目，入口及模块版本参数已更新。实际下载处理函数在模拟身份检查下返回完整包和attachment响应；真实匿名HTTP返回401，门户服务active。解耦复查通过：UI只链接下载，门户继续拥有身份检查及精确白名单，无新共享状态，不改账号数据或网关。

限制：浏览器预览工具超时，视觉和已登录浏览器实际点击下载未验收；未测试MP3Cut本身的剪辑或录音功能。

同日补充作品展示：工具分类数量改为2，增加MP3轻剪快速跳转、作品简介与「前往下载」按钮，复用既有分类、焦点和data-route导航，不增加后端状态。无演示素材，因此使用现有静态工具展示样式。补丁`win/scripts/server/add-mp3cut-showcase.py`，服务器备份`/var/backups/nuxus-homepage/mp3cut-showcase-20261015`；线上app模块已通过本机Node语法检查，入口资源版本更新。浏览器工具仍超时，实际视觉待验收。

用户随后提供实际软件截图，已替换MP3轻剪占位区域：原始PNG源保存在`win/server/homepage-assets/mp3cut-interface-20261015.png`，1958×1523，109521字节，SHA256 `7b9fa2e1fca75228c22d220d56514ce9bcf56bdc6b24553035b522f547d37c1a`。页面按完整比例缩放，可点击打开原图，未裁剪或重绘。部署脚本`win/scripts/server/add-mp3cut-screenshot.py <PNG路径> <SHA256>`，备份`/var/backups/nuxus-homepage/mp3cut-screenshot-20261015`；线上`/assets/mp3cut-interface-20261015.png`完整HTTP读取摘要与原图一致，线上JS语法检查通过。仅替换静态展示，无下载或鉴权改动；视觉布局待浏览器验收。
