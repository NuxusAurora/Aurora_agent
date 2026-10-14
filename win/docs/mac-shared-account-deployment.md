# Mac / Windows 共用账号与额度

2026-10-14用户明确授权同一账号、API key与额度两平台通用，并允许一次受控Windows后端切换。5284/Nginx及80/443入口保持；Windows账本仍由5286后端单独拥有，Mac5285通过受保护HTTP契约使用，不能共用/复制账号和账本文件。

部署基线为线上cf75452，只叠加本次Windows网关Program/TokenLedger及新增MacBilling；未发布其他并发功能或替换现用Windows客户端。原管理页现在管理共同账号与额度；网页在后端切换后需重新登录，桌面凭据和个人key保持。Mac模型为独立副本。

实际部署、PID/目录、摘要、零额度验证/撤销、清理和回退边界集中见[共享部署验证](../../mac/docs/shared-account-verification.md)。内部契约入口为`src/Aurora.Gateway/MacBilling.cs`，专检`tests/Aurora.SharedBillingChecks/`；令牌未知中断及幂等收据在同一原子账本提交，已存在共享收据时不能直接回退至不认识字段的旧版本。
