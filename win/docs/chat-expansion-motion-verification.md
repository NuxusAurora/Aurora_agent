# 聊天栏平滑开合 · 2026-10-12

用户在上一版重绘批次修复后仍看到闪烁，并指出聊天栏缺少展开动画。旧版探针记录点击后首帧已从44直接变为304，30次采样没有中间高度；`artifacts/evidence/chat-expansion/baseline/`保存该失败证据。

## 行为与责任

`MainWindow.ChatMotion.cs`拥有260ms余弦缓入缓出的高度过渡，原生窗口向上展开、向下收起，宽度及下沿保持固定；输入行额外空间也随高度过渡。再次点击从正在显示的高度反向衔接。收起时保留记录呈现至过渡结束，同时关闭记录区命中；之后才隐藏记录。系统关闭动画时直接采用目标几何。

`MainWindow.MessageExpansion.cs`继续负责目标布局与用户选定的开合状态；实际尺寸/位置仍调用现有注入回调，由`DesktopLayer.ResizeAndPlace`完成原生同步批次。没有修改Core、规划器、配置格式或聊天持久化。计时器运行在Dispatcher渲染优先级，每次重新定向停止旧计时器并从当前几何出发；重复布局通知不重启相同目标，关闭清理计时器和Tick订阅。

不能在`CompositionTarget.Rendering`回调中调整这个原生窗口：其`WM_SIZE`会同步再次进入WPF渲染，导致重入尚未恢复重绘的桌面容器。初次候选的Windows异常回执确认该调用链，后续实现采用独立DispatcherTimer避免渲染重入。最终没有修改平台重绘事务。

## 验证与限制

- 生产WPF窗口逐时采样展开、收起，分别必须出现至少3个不同的中间高度；每帧核实原生下沿与单行输入位置，误差至多1物理像素。
- 连续展开→收起→展开从当前高度衔接，完成后的状态以最后一次选择为准；收起保留记录呈现并禁用命中，完成后隐藏。
- 现有聊天记录/全文/编辑/滚动/草稿/错误/取消/思考优先回归，原生`WM_SIZE`仍检查容器在尺寸不一致时暂停重绘；异常高度后恢复重绘。
- 活动的高度过渡、提示与点击旋转同时运行时关闭，计时器和原时钟全部清理；light/pro切换期间开合不会抢占其旋转。模式验收的100ms中途断言改为检查逻辑收起状态，最终尺寸等待过渡完成。
- 保留既有深色、系统字体、圆角、紧凑输入与顶部模式选择；实际WPF中间帧预览检查通过。动画帧PNG及原生几何记录在`artifacts/evidence/chat-expansion/`，预览GIF仅由实际控件帧组成。计时器目标60Hz不代表实际桌面达到了60FPS。

实际完整Explorer桌面的逐帧像素/真实鼠标观感仍需用户观察；控件渲染与原生几何不能证明所有合成闪烁已消失。系统减少动画分支进行源码审查，没有修改用户的Windows动画设置。

最终候选使用已完成的持久聊天基线`87173ee`及本任务四个源码文件，排除进行中的DeepSeek网关。Release通过；正式Core用于最终探针。`delivery/message-smoke/message-expand.json`记录展开8/收起6个不同中间高度、87次原生尺寸、零暴露不一致，全文/滚动/草稿/快速反向/思考与取消通过；同一窗口的原有160帧标志验收通过。活动高度过渡/提示/角块同时运行时关闭及light/pro模式验收通过。15项RepairChecks和8项持久化检查通过，包含恢复WPF聊天后的紧凑布局与关闭释放。最终GIF：`artifacts/evidence/chat-expansion/delivery/chat-expansion.gif`。

正常关闭正式PID31728，仅原子替换已验证Aurora.dll，重启为32796；窗口和原生容器均可见、720×88物理尺寸（192DPI）、重绘恢复，正式Core保持。Aurora.dll SHA256为`2EF9FD9E25D3BBB459B784308D0096A0422BA3873F2E5A4220EA331F545F9545`，Core为`1DEDCC926F37EE609C6C960B2525BB7F959EE0CC1652508131396B468F17472B`；完整运行回执见`runtime-package.json`。正式输出已释放，后续发布须保留本动画和持久聊天基线。

## 解耦复查

通过（本次开合显示及直接调用链）。目标与过渡状态都归MainWindow显示层，平台定位通过已有明确的三参数回调，不引入Core/WPF反向引用或新的持久状态。快速反向替换计时器，旧sender检查阻止迟发Tick；正常完成、异常和关闭均解除订阅。请求动画与模式切换使用各自原有时钟，不被高度计时器接管。保留现有WPF显示与原生平台同步的必要依赖。

## 复现

```powershell
rtk proxy dotnet publish src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --self-contained false --artifacts-path <任务缓存>/build -o artifacts/chat-expansion-app --nologo
rtk proxy ./artifacts/chat-expansion-app/Aurora.exe --message-smoke artifacts/evidence/chat-expansion/<新目录>/message
rtk proxy ./artifacts/chat-expansion-app/Aurora.exe --message-close-smoke artifacts/evidence/chat-expansion/<新目录>/close
rtk proxy ./artifacts/chat-expansion-app/Aurora.exe --variant-smoke artifacts/evidence/chat-expansion/<新目录>/variant
```

测试使用独立配置、假规划器及生产控件，不发送真实AI请求或改动桌面图标。发布和运行包记录在同一证据目录的`runtime-package.json`。
