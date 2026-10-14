# Windows 空闲小提示（2026-10-13）

## 行为和入口

5分钟没有操作Aurora后，在输入条上方显示一条本地提示，12秒后收起；同一次连续空闲不重复显示。三次独立空闲依次显示「新开对话更省 Token」「我可以创建全新小组件」「小提示不会消耗 Token」，随后循环。点×或输入/点击/滚轮立即让位并重新计时；重启从第一条开始。

草稿、查看聊天记录、执行任务、登录/恢复窗口、启动/切换/打字动效及既有通知出现时暂停提示。隐藏停止计时，重新显示重新计时。提示不调用模型，不消耗Token，不写聊天/记忆/组件数据，不自动清空对话或创建组件。

入口为`MainWindow.IdleHints.cs`，独立时间状态为`IdleHintSchedule.cs`，显示为`IdleHintBubble.xaml/.cs`，原生层级为`IdleHintLayer.cs`。MainWindow构造时注册、请求开始记录活动；App提供`--idle-hints-smoke`独立验收入口。

## 构建和验收

从Git根目录运行，`<build>`和`<evidence>`使用本任务独立的绝对目录：

```powershell
rtk proxy dotnet publish win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <build> -o artifacts/idle-hints/app --nologo
rtk proxy powershell -NoProfile -Command "Start-Process -FilePath artifacts/idle-hints/app/Aurora.exe -ArgumentList '--idle-hints-smoke', '<evidence>' -WindowStyle Hidden -Wait"
```

候选入口`artifacts/idle-hints/app/Aurora.exe`；结果/预览保存到`artifacts/idle-hints/verification/`。候选不覆盖正式`artifacts/app`或`artifacts/exe`，本次不部署网关。

Release构建0错误/0警告。53项专项检查通过：注入单调时钟测试精确5分钟/12秒边界、轮换、连续空闲一次显示和实例隔离；真实WPF窗口测试原生Popup位置、非TOPMOST、原生尺寸保持、焦点保持、草稿/聊天/任务/通知优先级、隐藏/恢复、关闭及晚刷新清理；最后一条气泡在实际Explorer桌面挂载后验证位置和层级。被动展示时规划器调用数0、聊天数0；运行请求后的再次展示保持调用数、聊天内容和组件状态。

已查看三条实际WPF PNG：13号系统文字、左对齐、沿用InputSurface/InputInk/InputStroke、280宽紧凑气泡及明确关闭动作。没有渐变、装饰徽章或介绍段落；关闭按钮提供悬停/键盘焦点状态。提示无新增运动，不改变既有减少动画设置。

## 解耦复查

通过，范围为新提示及MainWindow/App接入链：时间/轮换归IdleHintSchedule，TimeProvider可替换；显示、定时器和事件归MainWindow，Popup及Input订阅关闭时解除，渲染订阅仅在气泡打开期间存在。IdleHintLayer只调整自己的原生Popup层级，不修改聊天HWND尺寸/位置或Explorer。既有通知通过当前视图根Panel的Popup只读状态让位，不读取额度/账号对象或依赖通知名称。未增加Core、Gateway、Protocol、工具或持久化依赖。

## 保留项

初次Explorer挂载验收观察到当前150% DPI的旧窗口高度被改为293.333，展开时目标302.379被DesktopLayer.Reveal拒绝。错误发生在既有ChatMotion→Reveal链路；本次未修改挂载或裁剪代码。最终53项验收在独立原生WPF窗口验证完整生命周期，并在真实Explorer挂载后验证紧凑气泡；未声称通过实际Explorer挂载下完整展开的视觉验收。初次失败诊断保存在`artifacts/idle-hints/verification/initial-native-region-error.txt`。
