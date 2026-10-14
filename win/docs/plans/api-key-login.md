# API key与登录方式

范围：Windows客户端与同版网关源码，独立候选；不部署生产、不修改Mac或恢复密码保证。

- 桌面右上角及右键入口为「登录」，点击先选择「登录账号」或「使用 API key」。账号经现有浏览器单次授权直接使用真实额度；key只调用v1/token校验，再保存/连接，不发网页登录或账号会话请求。
- 个人网页API keys支持创建（名称，最多20个有效key）与撤销，完整key仅创建时显示/复制；其他查询仅掩码。新建时回收自己的已失效key元数据，不删除独立结算历史。每个key沿用所属账号的有效额度和档位，不增加额度。有效期最多365天且不超过额度；重置密码、停用、角色变更、额度到期/撤销均令旧key失效。
- ApiKeyStore拥有独立version1 api-keys.json、哈希/账号Id与Revision/撤销及原子保存。依赖AccountStore.Profile与TokenLedger只读身份；AccountStore不反向依赖keys。GatewayCredentials组合既有session/legacy/key为可信LedgerAccess，Engine和工具无需了解认证流程。
- TokenLedger唯一拥有额度/预留/结算，用量归属仅由可信access进入reservation/settlement；HTTP不能自报key身份/额度。当前最多500条历史保留；旧/中断未知来源不推断为登录。key最新使用日期仅取保留结算记录。
- ClientAccess拥有Cookie/Origin/CSRF；keys端点不能按HTTP账号/额度字段选择身份。网页仅提交命令，文本用textContent，完整key不进入URL/浏览器持久存储；关闭创建结果/离页清空。
- 桌面窗口拥有选择/密钥输入/查询取消；MainWindow继续候选→DPAPI原子保存→发布，失败保留原连接。关闭/取消阻止晚发布并清空key。未采用用户key不自动撤销；账号未采用新会话继续尽力退出。
- 验收：创建/撤销/跨账号/Origin/CSRF/字段注入/零额度/持久恢复/坏文件/原子失败；key无需账号Cookie直接token/plan并和账号共享结算；账号用量显示登录使用；WPF选择/保存/取消/失败/退出/重启及宽窄网页实际预览。最终按以上依赖、状态与清理路径独立复查解耦。
