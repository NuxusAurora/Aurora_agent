# 共享账号 / 令牌 / 额度验证（2026-10-14）

用户明确授权同一账号、API key和额度在Windows/Mac通用，并允许一次Windows后端切换。5284与Nginx、80/443保持；Mac规划进程监听回环5285，Windows账本所在进程仍用5286。方案见[共享网关方案](plans/shared-account-gateway-20261014.md)。本节为部署前验证，生产上线回执另记录。

## 源码和边界

- Windows `Program.cs`、`TokenLedger.cs`及新增`MacBilling.cs`提供受保护`/internal/mac/resolve|reserve|settle`。随机服务凭据和回环来源均必需，4096字节边界，客户端令牌不能调用内部额度写入。
- Windows独占原accounts/key/tokens；预留与操作收据同一个原子账本提交。操作ID重放不重复预留、结算或调用模型；一个账号两端仍只有一个活动请求，共同限速/撤销/权限。Mac中断10分钟租约后保守结算，终态收据保留至少1小时，最多1000项，满时拒绝新共享操作。服务器重启未知预留只结算一次。
- Mac `SharedIdentity.cs`适配身份/额度与限定网页登录代理；`IPlanQuota`使原独立模式仍可运行。Mac不打开Windows数据目录，不建立第二套共享账号库；用户Bearer不进供应商、组件或工具。Cookie/CSRF/Origin保留，Mac模型管理复用共同管理员身份但写独立Mac配置。
- Mac `GatewayEngine`始终使用本平台提示和工具。模型配置按授权复制为独立文件；后续不会随Windows配置变化。5285管理页与5284管理页操作同一套账号/额度，模型设置分别对应本平台。

## 验证

- Windows共享账本专检17项：幂等预留/结算、跨账号/档位拒绝、跨平台互斥、累计实际用量、到期/撤销/重启、合法长模型名和损坏收据拒绝，不包含真实供应商调用。
- `mac/server/tests/shared-identity.cjs`28项，启动两个真实Kestrel进程和本地模型fixture：共同账号登录/key/额度、网页登录、S256/单次码、共同管理员、独立模型编辑、CSRF/Origin、Mac提示、回应丢失、共同忙碌/撤销/退出、取消收尾及无凭据快照。需要`AURORA_SHARED_TEST_ROOT`及两平台候选DLL的`AURORA_WIN_TEST_DLL`/`AURORA_MAC_TEST_DLL`，测试目录每次独立。
- 既有Mac网关33项、Windows网关462项回归通过。最初Windows检查缺少新并发项目Aurora.Work的隔离assets，补做该项目还原；一次检查漏传必须的测试目录参数，补齐后通过。未修改其他任务源码或回避检查。
- Python部署器AST、shell部署入口及Node联动脚本语法通过；Linux候选从已提交线上基线叠加本次三份Windows网关文件构建，Mac使用本次提交的独立源文件。部署包记录基线、提交和文件摘要，不夹带并发未发布功能。

## 解耦复查

**有保留项**：额度只由Windows账本拥有，Mac通过明确HTTP适配依赖该服务可用性；登录/管理页安全会话也由共同身份服务拥有。Mac模型与规划/工具生命周期保持独立，无文件共享、跨平台程序集引用或前端直写账本。取消后的结算使用独立服务超时，掉回应可按同一操作ID重试；未知状态按既有保守结算原则处理。

使用共享预留后账本包含可选`foreign_operations`字段。不允许用旧账本覆盖新增用量；有共享收据时，旧Windows二进制无法直接读新版字段，部署失败保留兼容的Windows后端并停止Mac，后续按受保护回执修复。已授权后端切换会重置内存网页Cookie，桌面凭据和账号/key仍保持。Mac客户端/现用Windows客户端、Mac安装包和更新清单不属于此服务器变更。
