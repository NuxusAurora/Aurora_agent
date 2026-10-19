# 网页密码保存（2026-10-19）

Aurora 空间的登录表单使用 `autocomplete="username"` / `current-password`，明确同源 POST 登录目标。认证及会话确认成功后，向支持 `PasswordCredential` 的浏览器密码管理器请求保存；保存提示、批准及下次填充由浏览器控制。缺失接口、拒绝、同步异常或未结束的保存请求均不阻塞登录。不主动读取保存的密码或自动登录，网页不持久保存凭据。

密码输入保留到登录表单被账号界面替换后再清空，兼容浏览器原生表单识别；请求对象仍在 `finally` 清空密码。注册、游客、失败登录及失败会话检查不请求保存，注册仍只有邮箱/昵称。退出不删除用户在浏览器中保存的密码。

## 源码与复验

- `win/scripts/server/remember-login-password.py --prepare <snapshot> --output <candidate>`：输入当前网站 `app.js` / `index.html`，唯一锚点匹配后生成候选；来源变动或重复应用时停止。
- `node win/scripts/server/check-remember-login-password.cjs <candidate> <evidence> [--live]`：使用 Edge 与 Playwright；可通过 `AURORA_PLAYWRIGHT` 指定已有模块。仅静态资源使用网站，所有认证/会话请求及密码管理器均模拟，不写生产账号或发送邮件。
- 部署同一 Python 脚本，传 `--deploy --expected-app-sha256 <原始app摘要> --expected-index-sha256 <原始入口摘要>`。持有既有 `aurora-release.lock`，核对实际当前目录与两份来源摘要，原子替换两文件，失败恢复。没有数据库、后端、网关或客户端改动，无需 .NET 构建/本机安装。

## 实际验证

候选 12 项 Edge 场景通过、退出码 0：桌面/390px 成功登录、认证失败、会话失败、保存拒绝、同步抛错、保存未结束、构造失败、浏览器不支持、缺少 store、注册、游客；另检查成功后清空旧表单、退出/重载、无静默读取、密码空白保持、请求使用 POST、网页存储无凭据和无页面异常。1440/390px 截图已目检，既有布局、字段标签与聚焦反馈保持，无横向溢出。Python AST、候选确定性和缺失/重复/已应用锚点拒绝检查通过。测试路由在关闭页面前等待完成，不将提前输出通过后发生的清理异常计为通过。

解耦复查通过：仅既有登录成功路径调用无状态的浏览器适配函数；平台独占保存与批准，适配异常自行消化，无反向依赖及新持久状态；原表单替换负责敏感输入清理。注册、游客、会话验证、退出及网站其他模块继续使用原边界。

浏览器原生保存弹窗的实际批准与跨次启动填充需要本人正常浏览器使用确认；隔离回归不代表已在本人密码库中保存成功。采用标准表单语义兼容未提供 PasswordCredential 的浏览器，具体保存/填充受其设置和策略控制。接口依据：[MDN store](https://developer.mozilla.org/en-US/docs/Web/API/CredentialsContainer/store)、[Google 登录表单实践](https://web.dev/articles/sign-in-form-best-practices)。

## 部署状态

候选已验证，尚未部署。入口版本 `20261019-remember-password1`；候选 app.js SHA-256 `1fff3b2dff794ef258720bfbc7fd984cc05c0f2d96943ca565e10d872c6f60ad`，index.html SHA-256 `34ffb00c3f65ab71359976f77d7567203a1732f277735d320f5d3fd438d570e3`。
