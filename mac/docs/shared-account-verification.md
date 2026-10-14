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

## 实际服务器部署

2026-10-14部署成功。源码主提交`dc828e56767b4ca738031cce0084052d3af03b0f`；Windows候选以已上线`cf75452`为基线，仅叠加本次`Program.cs`、`TokenLedger.cs`和`MacBilling.cs`，三个原始源码SHA-256在回执中；未部署并发的个性化/办公任务功能。Mac使用该主提交的完整独立网关源码。680份载荷摘要及95,773,370字节归档SHA-256核对成功，归档为`fbcadaf903b6794ec7737623a85d314ab390fe72081d56e0baf00291008509be`。

- Mac服务`aurora-mac-gateway.service`为active，PID3525898，`/opt/aurora-mac-gateway/current`指向`releases/1.1.0-shared-20261014-dc828e5`；实际监听仅127.0.0.1:5285，health为macos/shared/provider_configured=true。
- Windows后端按授权由PID3509197切换为3525818，仍监听5286；current为`/opt/aurora-gateway/releases/aurora-gateway-shared-1.1.0-shared-20261014-dc828e5`，5284回环入口health正常。原service/credentials/drop-in及所有Nginx文件摘要保持，Nginx主PID6832及启动时间保持；80/443及客户端更新入口未改变。
- Mac模型配置从当前有效Windows状态复制到本服务私有文件，独立服务用户/目录/环境凭据；没有Mac accounts.json/tokens.json/ledger.lock/api-keys.json。共同管理员密码与网站仍由Windows身份服务拥有。
- 实际Linux两候选先用临时端口和隔离数据启动，通过共同零额度身份检查，未使用生产数据或调用模型。生产验收另签发0额度临时验证令牌：5284与5285返回相同额度，受保护resolve返回同一身份；随后撤销，两个端口均拒绝。该撤销验证记录保留在账本，原令牌记录逐条相同，accounts/key/provider文件摘要相同；没有收费供应商调用。
- 服务器部署全程持有既有发布锁。受保护回执/数据配置备份在`/var/backups/aurora-gateway/aurora-gateway-shared-1.1.0-shared-20261014-dc828e5/`，`shared-deployment.json`记录结果，`previous-release.txt`记录cf75452上一版。
- 按既有保留政策，Windows当前及上一版cf75452保留，更早b08e284版本删除；受保护备份保留。清理回执为上述目录的`cleanup.json`，本次Ubuntu上传/隔离测试目录已删除，5284/5285再次健康。

本地持久证据：`mac/artifacts/server-deploy/shared-1.1.0-dc828e5-20261014/`中的源码清单/载荷/归档校验及`evidence/deployment.json`、`cleanup-output.txt`、四组main检查日志。生成物忽略，不进入源码Git。既有Mac1.1.0 arm64安装包保持原SHA-256`d31c4bbf18e9df5e5bb9f6fb60dd2bdd5191b941a440f9afb7a13a106aaa4bc9`，客户端协议无需因服务器变更重新打包；ZIP安装入口问题另由DMG修复任务处理。实际Mac客户端安装/权限及收费模型端到端仍待用户在Mac验收。
