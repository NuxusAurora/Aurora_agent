# Aurora-light / Aurora-pro · 2026-10-12

## 本次范围

点击输入条标志展开聊天，在顶部选择 Aurora-light 或 Aurora-pro。light保留三个三角角块，pro围绕同一中心六边形增加另外三个角块，六条边都有三角形。选择保留草稿/当前聊天/桌面状态，收起后仍显示对应标志，重启恢复。忙碌时禁用选择，结束/取消恢复；两种标志共享现有思考时钟和缩放，分别按120°/60°对称回位，所有七个形状在关闭时清理。

用户反馈底部被切断后，实际WPF布局读回发现28高的MarkToggle位于24高输入行，LayoutInformation.GetLayoutClip返回裁切几何。将纵向padding从3减到1、输入行最低高度从24改到28，展开高度测量同步使用16的外框开销；保持360×44窗口和28×28图标。修复后紧凑/展开真实控件的图标完整，裁切断言通过。

## 验证

Release隔离源/输出构建通过；原有聊天展开及pro的160帧动画回归通过。实际控件渲染已检查：单色、系统字体、两项有图标的选择、明显的选中和键盘焦点、独立滚动记录；仅按已有设计系统做局部增加，未发现通用渐变/玻璃/重复卡片等模板视觉。选项只显示Aurora品牌名称。

`--variant-smoke`验证3/6角块、固定紧凑尺寸和底部无裁切、草稿/聊天保留、保存/重载、无效配置默认light、写入失败保持原选择、请求期间禁用（包括事件绕过保护）、30帧七图形同步缩放与固定中心、取消恢复、pro请求途中关闭等待清理。`--message-smoke`以保存的pro偏好运行为聊天回归，检查全文/滚动/输入/提示/反向过渡/原生尺寸以及160帧共享时钟。

```powershell
dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <独立构建目录> -o artifacts/variant-app --nologo
artifacts/variant-app/Aurora.exe --variant-smoke <独立新目录>
artifacts/variant-app/Aurora.exe --message-smoke <另一个独立新目录>
```

两个入口共用消息验收互斥量，需串行。正式实例可以继续运行，探针位于上半屏；不调用真实AI、不整理桌面、不发送原生鼠标/键盘。预览和JSON回执在 `artifacts/evidence/agent-variant/`，独立程序在 `artifacts/variant-app/`。真实鼠标切换和最终桌面观感仍由使用者确认；控件预览、原生容器读回和编译分别作为各自的证据。

源码提交8bf1ef0。候选基于已提交聊天/Luna源，只加入本任务改动，运行验收使用正式Core；未纳入进行中的上下文/图标和后续聊天闪烁修改，保留其工作区内容。正式输出释放后正常关闭、只替换Aurora.dll并重新打开为14560；字节摘要与验证候选一致，正式Core摘要未变，WPF→ClearDesk.DesktopHost→Progman挂载和可见性确认。回执 `artifacts/evidence/agent-variant/deployment.json`，Aurora.dll SHA256为 `9AC79994D95BB3AD342C7E69FC0CD0995592287B488C494F0C06B1E85177D402`。构建后其他任务继续修改源码，本次测试结论只对应该候选/正式产物，不覆盖后续改动。

## 解耦复查

通过，范围为App→偏好适配器→MainWindow选择和现有动画/消息生命周期。AgentVariantPreferences只读写agent-variant.txt中的light/pro，原子替换成功才提交当前选择；失败不改变显示。MainWindow通过明确Select更新偏好，不写组件/Core/撤销栈，也不从聊天记录推导规划器上下文。App注入独立正式/测试数据路径。新角块复用同一ClockGroup和ResetMark清理；忙碌期间不会改变正在运行的动画，旧点击回调仍有代次保护。保留现有WPF窗口内部的视图协作，没有引入全局状态或新网络依赖。结构检查与功能/视觉检查分开记录。

## 后续 DeepSeek 接入

用户明确计划之后购买令牌，本次未把图标切换称为已经生效的实际模型切换。当前真实调用保持Codex配置。未来客户端只发送产品模式light/pro及用户自己的Aurora会话凭据，服务端选择供应商模型、执行用量控制并持有用户购买的DeepSeek密钥；不把供应商令牌打包、保存在客户端偏好或通过响应返回。

2026-10-12核对 [DeepSeek官方模型说明](https://api-docs.deepseek.com/quick_start/pricing/)：预定服务端配对light→`deepseek-flash`、pro→`deepseek-v4-pro`。实际接入时再次核对模型标识。两个模型支持工具调用及Responses API；后续须保留本地桌面工具与审批执行边界，不把普通聊天HTTP回复当成已经完成桌面操作。

接入前需要用户购买令牌、确定自有服务端地址和客户端认证方式，并验证两个模式的真实请求、供应商故障、取消、结果读回和用量控制。上述服务端和真实DeepSeek调用尚未实现/验证。
