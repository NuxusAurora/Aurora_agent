# 整理桌面配套发布验证（2026-10-14）

Windows 客户端 1.0.4 与配套网关已发布到自有服务器 111.229.103.70。发布源码为已验证并推送的 main 提交 `ca1d2471640dfd500144fde572acf4ecc254b100`，不是后续 main 的全部改动；后续运行时提示精简提交不包含在此包。本机保留 1.0.2，用户手动更新并验收实际整理。

## 验证

- 从上述提交干净快照构建完整 Windows 包、x64 单文件包和 Linux x64 网关；网关 422 项通过，两个 Windows 包的整理探针各 20 项通过，更多功能探针分别 34/33 项通过。整理探针仅使用独立组件/底栏配置，短暂任务栏测试已恢复。原功能及解耦结论见[整理桌面验证](desktop-organization-verification.md)。
- 同生产网关、Protocol、Core 程序集在服务器隔离 HTTP 实例及独立临时账本中连接真实供应商：旧协议 light“连接成功”、light/pro 首次整理均先问风格；明确“极简风格，其余没有附加要求”后，light 返回近期软件、任务栏状态、壁纸检索工具规划。4 个样本共 42774 Token，测试预留为 0，未执行桌面工具。临时供应商配置副本和账本已清理，生产账号、账本和供应商配置摘要保持。
- 原 DPAPI 保存账号仍可认证，旧协议与新整理请求均因生产额度耗尽返回 402；额度上限 120000、已用 125369、预留 0、剩余 0。本任务未调整额度或用量，真实供应商测试不代表此生产账号已能付费请求。
- 经现有 5284 隧道完整下载服务器发布包，调用实际 ClientUpdates 校验：旧版 1.0.2 识别 1.0.4，长度、SHA-256、PE x64、Aurora 产品/版本及完整单文件结构通过；没有启动安装器。两个本机旧版文件 SHA 与发布前一致，原 Aurora 进程 PID 32868 继续运行。

完整自主选壁纸、8 个近期软件、隐藏图标、习惯组件、任务栏自动隐藏以及全部实际结果汇报，仍待用户更新后实桌验收；模型规划、技术探针不等于完成用户桌面整理。Mac 未修改。

## 发布与证据

客户端清单：`http://127.0.0.1:5284/updates/windows/latest.json`。资产路径：`updates/windows/1.0.4/Aurora-win-x64.exe`，大小 167896764 字节，SHA-256：

```text
fe3473606e08f50d74807f887c885c6d6b6c026dd230232a45872ce92653008d
```

网关 current：`/opt/aurora-gateway/releases/aurora-gateway-upload-desktop-organize-20261013-6b17-v104`。完整包 341 文件（含部署文件及摘要），部署前活动预留为 0；服务和 nginx active，health 为 ok。保留账号、账本、供应商配置、凭据、service/drop-in、既有 nginx 配置摘要；业务继续回环 5286，经原 5284 入口，未改 80/443。客户端发布后再次核验网关业务二进制及数据不变。

持久候选和证据：`win/artifacts/client-updates/1-0-4-desktop-organize-6b17/`（不提交生成物），包括 app、exe、完整 gateway、upload 及 evidence。evidence 内有 build-proof、网关/客户端部署回执、真实供应商样本、生产额度、完整下载、发布前后本机与服务器证据、实际 WPF PNG、公开验证源码。构建记录里的临时源码路径已清理，重建应使用上述 Git 提交。

## 手动更新与回退

保持既有 SSH 隧道，打开聊天→更多功能→更新，确认 1.0.4 后点击“安装并重启”。本任务没有替用户执行安装或重启；登录时不自动更新。AI 整理前需由管理员补充该账号额度，再输入“整理桌面”，答复风格及附加需求，检查实际桌面和最终结果记录。

生产网关原 current 为 `/opt/aurora-gateway/releases/aurora-gateway-upload-invalid-request-20261013-e7c2`；受保护备份为 `/var/backups/aurora-gateway/aurora-gateway-upload-desktop-organize-20261013-6b17-v104`。客户端清单更新前为 1.0.3，备份在 `/var/backups/aurora-updates/aurora-client-update-1-0-4-desktop-organize-6b17`。回退沿[网关运行手册](gateway-runbook.md)和[更多功能验证](more-functions-verification.md)的既有部署脚本及数据保护规则。新版客户端带整理能力字段，不能把已升级客户端与旧网关单独组合回退；仅恢复旧清单也不会自动降级已安装客户端。保留不可变版本资产和备份，不用旧账本覆盖新增生产用量。
