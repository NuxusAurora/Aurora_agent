# 聊天HTTP400排查（2026-10-13）

## 已确认原因

现用进程PID21564来自`artifacts/more-functions/exe/Aurora.exe`，产品版本`1.0.2+4fd02e1cee91cb96cf58fd53572f3171665162fb`。客户端GatewayPlanner发送非null的`soul`人格字段。线上`current`实际仍为`/opt/aurora-gateway/releases/aurora-gateway-upload-all-features-20261013-6059aa6`；这个提交的GatewayRequest没有Soul，HTTP JSON采用未知字段拒绝，绑定阶段返回HTTP400空响应。客户端将400映射为“网关拒绝了无效请求”。

经既有SSH隧道对照：同一合成请求、不带凭据，不带soul时HTTP401并返回`unauthorized`；仅加入`soul="# Aurora"`时HTTP400空响应。未发起模型调用、未修改账号或用量。health正常、provider已配置，因此单独健康检查不能证明协议配套。

## 配套候选与验证

从已提交main `91f6417`导出独立源码快照，排除当前桌面整理任务全部未提交源码。Release网关检查构建0错误/0警告；415项通过（替换供应商），含真实认证Kestrel/客户端人格与记忆传输、严格未知字段拒绝、旧客户端、账号与额度、工具续接、取消清理及Token提醒。

Linux x64自包含完整网关发布通过，共341个文件、110317942字节，包含已有部署脚本、service及SHA-256清单。稳定交付目录：

- `artifacts/gateway-invalid-request-20261013-e7c2/gateway/`：完整候选；`package.sha256`摘要`A32DEB2CD09467085B8E57847DA2AEF9A866F77A471C9F021F43A9AF5AE171A5`。
- `artifacts/gateway-invalid-request-20261013-e7c2/evidence/`：415项结果、无凭据诊断脚本和两组请求/响应。

候选构建采用`dotnet build tests/ClearDesk.GatewayChecks/ClearDesk.GatewayChecks.csproj -c Release --artifacts-path <独立checks-build>`，运行其中`bin/ClearDesk.GatewayChecks/release/ClearDesk.GatewayChecks.dll <独立check-results>`。发布采用`dotnet publish src/Aurora.Gateway/Aurora.Gateway.csproj -c Release -r linux-x64 --self-contained true --artifacts-path <独立linux-build> -o <候选gateway>`。所有shell命令通过rtk执行。

## 生产部署与实际验证

用户本轮明确确认部署后，生产`current`已切换到`/opt/aurora-gateway/releases/aurora-gateway-upload-invalid-request-20261013-e7c2`，service与Nginx均active，health正常、供应商已配置；341个发布文件清单核验通过。Mac及本机Aurora未替换。

上传路径为`/home/ubuntu/aurora-gateway-upload-invalid-request-20261013-e7c2`。清单摘要、原current及零活动预留核验后，通过已有`deploy-release.sh`部署。`aurora-update-host.conf`继续覆盖业务监听为127.0.0.1:5286，5284仍为Nginx代理及手动更新入口；credentials/service/drop-in、所有Nginx文件及latest.json摘要复验保持，原80/443不改。受保护备份`/var/backups/aurora-gateway/aurora-gateway-upload-invalid-request-20261013-e7c2`保存原release/service/配置/持久数据；部署开始前无活动预留，部署结束时所有既有数据文件摘要保持。

部署后同一无凭据soul请求返回401，已通过协议绑定，不再400。原本机DPAPI桌面会话认证通过。进一步直接引用现用1.0.2完整包的Core/Protocol DLL、只读加载原GatewaySettings，通过既有SSH隧道发送带人格/记忆能力及全部客户端能力标记的无操作light请求：真实供应商返回“连接成功”，无工具/动作/记忆候选；响应用量9579 Token，真实账户累计用量增量恰为9579，预留0，账号身份与总额度保持。未在真实客户端对话、记忆或桌面数据中写入测试内容。此后tokens.json的正常结算更新不属于部署数据破坏。

证据新增`evidence/deployment.txt`、`real-provider-result.json`、两份post响应及`live-check/`。后续复验可用其中LiveCheck.csproj以独立`--artifacts-path`构建，再运行`LiveCheck.dll <ClearDesk数据目录> <结果.json>`；该命令会产生一次真实模型费用，不能用作无费用健康探测。原无凭据probe.ps1不产生模型费用。

回退参考受保护备份中的previous-release/service/config/data及已有部署脚本失败处理。成功运行后新Token提醒字段可能已随正常结算持久化，旧版严格JSON不能保证读取；不得只换旧current后假定成功，恢复旧数据前须核对最新用量及会话差异。回退本轮未执行。服务重启使网站内存会话失效，需要重新登录；原桌面持久认证已验证可用。未另行操作用户聊天窗口，真实模型验证经同版本客户端Protocol进行。

## 解耦复查

通过（已部署配套网关范围）：Protocol保留严格字段与能力校验，GatewayPrompt.Build拥有人格及能力提示，Engine消费同一工具启用快照；人格不改变工具/审批/认证，服务器不读取本机人格或记忆文件。415项中的人格权限隔离、旧客户端、认证/账本和取消释放，以及生产同版本Protocol/原DPAPI会话/实际用量结算支持这些边界。未删除soul或记忆绕过拒绝，未引入新接口或共享状态；实际回环拓扑及配置摘要保持。
