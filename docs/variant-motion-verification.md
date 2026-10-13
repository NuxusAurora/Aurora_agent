# light/pro切换动画 · 2026-10-12

选择pro后，输入条的三个角块先旋转，180ms后另外三个角块依次缩放并淡入，800ms完成一圈；切回light时反向旋转、收回三个角块。中心六边形固定。原生28高图标、360×44紧凑窗口和已有聊天布局保留。快速反向从显示中的角度/生长值衔接；减少动画直接显示最终形态。偏好保存成功才开始动画，草稿与记录保留。

## 实际验证

隔离Release发布通过，测试时使用正式Core。候选为63a6c04上下文/图标基线加已完成39fd714闪烁修复及本次改动；部署前逐项比较全部运行源码，仅规范化Git换行，候选与当前运行源码一致。后续聊天持久化的修改不属于这个候选。

`--variant-smoke`通过72个真实控件切换帧：先旋转再生长、反向收回、中心固定、透明度与缩放同步；快速反向保持当前值、最后选择获胜。长草稿下切换中开合聊天保持动画和完整图标，中心提示/点击反转不叠加。减少动画使用生产选择边界的关闭动画参数，没有修改Windows设置。请求开始清理切换、忙碌禁用且程序触发不可绕过、30帧七图形思考同步、取消恢复、偏好保存/重载/失败及活动切换关闭清理均通过。

同一最终程序集的pro `--message-smoke`通过聊天全文/滚动/草稿/长输入、连续点击、原生重绘批次/首帧/固定下沿、请求优先、取消/关闭和160帧原思考周期。测试调用真实WPF控件事件，使用替换规划器和独立数据，不调用真实AI、改动桌面图标或发送原生鼠标输入。

实际控件逐帧及放大图已检查，保留单色图形、固定中心和克制时长，没有增加闪光、装饰或布局。采用ios-hig-design的清晰/减少动画原则、widgetkit的紧凑尺寸与中断状态、avoid-ai-design的局部组件范围复查。GIF由实际渲染帧按采样间隔生成，便于查看生长顺序；完整桌面上的鼠标操作和观感仍待用户观察。

```powershell
dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <独立构建目录> -o artifacts/variant-motion-app --nologo
artifacts/variant-motion-app/Aurora.exe --variant-smoke <独立新目录>
artifacts/variant-motion-app/Aurora.exe --message-smoke <另一个独立新目录>
```

两个入口共用消息验收互斥量，串行运行；message-smoke的独立data/agent-variant.txt写入pro可复验本次pro回归。结果位于`artifacts/evidence/variant-motion/variant-final/`、`message-pro-final/`，其中variant-close.json确认关闭前切换活动且关闭后所有切换时钟移除。`switch.gif`和`switch-frames.png`是实际帧预览，完整独立候选在`artifacts/variant-motion-app/`。

## 解耦复查：通过

检查MainWindow.AgentVariant、XAML变换、MessageExpansion两处旋转优先条件、StartThinking/RefreshAgentVariant及Closed调用链。偏好仍归AgentVariantPreferences；切换的ClockGroup、代次及瞬时显示值归MainWindow.AgentVariant。新增VariantRotation和三个VariantScale与请求的ThinkingRotation/七个MarkScales分开，不占用原请求时钟。每次替换先移除旧时钟，完成/思考开始/关闭统一清理；旧完成回调不能恢复新的模式。消息显示层只通过现有内部视图状态协调，平台重绘回调保持原契约。

没有新增Core/规划器依赖、网络路由、全局可变状态或独立定时器。Core、聊天数据与AI配置未修改；现有请求和取消边界保持。生命周期断言、最终diff及受影响调用方支持上述结论，独立于功能和视觉验证。

## 正式运行

正常关闭原聊天主窗口21328，原子替换Aurora.dll后重新打开24748，WPF→ClearDesk.DesktopHost→Progman、可见、192 DPI的720×88原生尺寸确认。更新辅助脚本最初误匹配组件窗口，尚未替换文件；已限定Aurora聊天主窗口，正常重启恢复已保存组件。正式Core未替换。部署回执、源摘要及旧程序集保存在本次证据目录。

- Aurora.dll：`1117C13C50B574361F94BDC6537CC28A6BD79BA8E762896232741510E7E02187`
- ClearDesk.Core.dll：`544960F8AA66AE72D1317762D4AB1EB76EF3E1B9D268FE880B38EC475A40FEF0`

测试结论对应此程序集，不覆盖之后的并发源码修改。当前真实AI仍按原Codex配置运行；未来DeepSeek的计划见偏好验证文档。
