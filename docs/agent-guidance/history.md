# 规则迁移与历史索引

2026-10-14：精简根与 Windows AGENTS，将重复技能表和显示实现契约移到本目录。未改程序、Mac、生产服务或现用客户端。小任务从 AGENTS 按领域读取，无需加载本页或原文快照。

## 原文归档（仅溯源，不是生效指令）
- [根规则快照](root-20261014.txt)
- [Windows 规则快照](windows-20261014.txt)

快照保存本次修改前完整磁盘文本（仅规范换行与末尾空白），包含已有未提交的规则更新。保留历史细节不代表旧规则继续生效。旧 Windows 段落中的 docs/src/artifacts 路径相对 win/；历史部署状态也不代表现在仍待部署或已部署。

## 已消除的冲突
| 旧说法（不再生效） | 当前规则与读取入口 |
| --- | --- |
| 无网关回退 Codex、共享 Codex 工具、替我批准 | GatewayPlanner + NativeToolRuntime，本机按次确认；[原生工具](../../win/docs/native-tools-verification.md) |
| 固定 13 工具、只能本机截图、无搜索/看图 | 能力协商：旧客户端 13、新桌面创作 19；上传图片单独确认；[桌面创作](../../win/docs/desktop-create-verification.md) |
| 点击账号直接打开网页、桌面输入账号密码 | 登录先选账号/key；账号再进入浏览器单次授权；[API key](../../win/docs/api-key-login-verification.md)、[浏览器授权](../../win/docs/browser-login-verification.md) |
| 管理员一次性票据自动登录 | 用户名密码；票据仅无管理员时首次设置；[管理员密码](../../win/docs/admin-password-login-verification.md) |
| 12 轮/32768 字符/固定输出/滚动工具窗口 | 完整活动对话与模型规格；[记忆库](../../win/docs/memory-library-verification.md) |
| 底栏只能显式拖入 | 同时允许经确认的真实近期软件；[整桌整理](../../win/docs/desktop-organization-verification.md) |
| 原生窗口开合缩放或暂停重绘 | 一次分配、只改可见裁剪；[重绘](../../win/docs/chat-redraw-visibility-verification.md) |
| Windows GitHub Release、直接更新本机正式包 | 自有服务器、独立候选、本机留旧版、用户手动安装；[服务器流程](../../win/docs/server-release-workflow.md) |
| 旧固定模型映射 | deepseek-flash，light=low/pro=max；[桌面创作](../../win/docs/desktop-create-verification.md) |

## 重要约束去向
- 平台隔离、小修复范围、发布禁区、提交/合并/推送：根 AGENTS。
- 工具审批、恢复封存、完整记忆、双登录、桌面创作：win/AGENTS。
- 注册限流/零额度、Cookie/Origin/CSRF、单次码期限、回环校验、凭据撤销与失败清理：[浏览器授权](../../win/docs/browser-login-verification.md)、[个人入口](../../win/docs/client-entry-verification.md)、[API key](../../win/docs/api-key-login-verification.md)。
- 账号密码哈希/锁定/会话、管理员角色复验/最后管理员保护、首次设置、旧协议兼容：[账号登录](../../win/docs/account-login-verification.md)、[管理员密码](../../win/docs/admin-password-login-verification.md)。账号登录旧 UI 描述不覆盖双入口规则。
- ProviderSettings 原子快照/密钥保密、TokenLedger 预留/结算/历史、回环 Host/来源、管理站浏览器安全：[网关运维](../../win/docs/gateway-runbook.md)、[管理网站验证](../../win/docs/gateway-admin-verification.md)。旧票据自动登录描述不生效。
- 模板/底栏事务、聊天显示和持久化、动画资源归属、图标恢复、歌词真实性：[显示与桌面契约](desktop.md)。
- 技能触发及路径：[技能索引](skills.md)。2026-10-12 的全量扫描记录只保留在快照，不要求后续重复扫描。

后续更新当前规则及对应主题文档，不修改快照，也不把快照整段贴回 AGENTS。
