# 邮件确认后完成注册

用户于2026-10-15选择：注册页先填邮箱/昵称，可跨设备打开邮件，确认页首次设置密码；邮件确认前注册不完成、不可登录。

## 已完成实现和验证

- `win/server/portal-registration/patch_registration.py`只修改门户signup/login/verify/session及网页对应表单；`verified_at`继续作为唯一激活标志，无数据库迁移。新待确认记录仅存不可用密码占位，验证成功时在user/token事务内写入首次密码哈希、激活、消费所有同用户邮件token并撤销旧会话。
- 邮箱确认前的登录统一拒绝；旧未验证浏览器会话同样拒绝，不能进入Aurora SSO、后台或下载。登录对未验证/不存在账号使用同一dummy密码哈希工作量，提交前再次核对激活状态及密码版本。
- 注册API不接受password；确认API必须包含至少8位的首次密码。验证无效token不进行密码哈希，保留Origin/CSRF、限流、单次/过期校验及原有锁顺序。邮件GET打开不自动修改账号。已验证账号重复注册不改密码，原账号、Gateway绑定、角色和额度不变。
- 原门户30项、新增注册6项、SSO7项、邮件提供者5项通过，共48项。原`test_email_owner_reclaims_squatted_signup_and_revokes_attacker`及`test_inflight_old_password_login_cannot_survive_verification`均通过；旧fixture仅调整signup输入和“未验证不可登录”预期，安全断言保留。
- Edge模拟API浏览器检查通过：注册只有昵称/邮箱、确认页一个首次密码字段、成功回登录、重置密码仍有新密码与确认字段、无页面异常。没有创建生产测试账号或发送测试邮件。
- 解耦复查通过：激活和凭据属于门户，前端只提交表单；SSO从门户session派生身份，无新增共享状态、计时器或事件订阅。Gateway代码/服务不变，已有session契约变化由后端统一执行。

## 部署与恢复

`deploy_registration.py`使用既有服务器发布锁，对部署当时的API/网页/tests做唯一匹配补丁，备份至`/var/backups/nuxus-homepage/registration-confirm-20261015`，只重启`nuxus-portal-api`并检查ready；失败恢复源码，不覆盖数据库。发布前先并入main并验证实际提交，上传该提交的干净源码。

隔离测试：复制当前`/opt/nuxus-portal/{portal,tests,migrations}`到任务目录，运行`patch_registration.py --api portal/api.py`、`patch_tests.py tests/test_portal.py`，再运行原门户/提供者及新注册/SSO测试。所有fixture使用临时SQLite、模拟邮件和私有网关。

浏览器：`check_registration.cjs <候选目录>`使用安装的Edge和Playwright，`--live`读取线上静态源码，账号API仍模拟。脚本不提交生产注册/验证。

## 接续

源码已并入main并推送，部署提交7392efa。门户部署成功，备份/receipt.json位于`/var/backups/nuxus-homepage/registration-confirm-20261015`，ready通过；Gateway未重启，数据库未迁移或回写。

已部署源码使用临时SQLite/模拟邮件复验41项全部通过（门户30、注册6、邮件提供者5），两项原安全回归已修复。SSO7项在同一候选源码上通过。线上实际静态资源的Edge表单检查通过，API仍模拟；线上额外验证注册阶段提交password/确认阶段缺少password均422，匿名SSO/账户/后台/下载仍401，没有提交有效生产注册或发送测试邮件。

网页app缓存版本`20261015-registration1`。截图保存到`D:/Code/codex/codex-work/服务器/portal-registration-confirm-20261015`。真实邮件送达及本人新账号首次注册由用户日常使用验收。旧待确认邮件打开新页面后需首次设密码，旧未验证账号使用邮件确认流程完成注册。任务独立缓存和worktree在最终记录并入main后清理；受保护备份保留。
