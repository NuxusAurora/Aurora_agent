# Light 标志居中（2026-10-15）

MainWindow.xaml / MainWindow.ProLayout.cs 将标志按钮垂直居中。Light 三角图形的实际范围为 y=1…23.5，32 单位画布下半部留白较大；在 Viewbox 的旋转变换之后补偿 3.28125 个显示单位，保持内部旋转中心。Pro 偏移为零，不修改账号、历史、窗口尺寸或动画状态。

专项入口：`Aurora.exe --light-mark-smoke <独立目录>`。实际检查收起、展开、Pro 返回 Light 的图形边界中心与输入行中心一致，以及 Pro 零偏移；保存 PNG 和 summary.json。2026-10-15 独立候选构建和专项通过，收起/展开截图已目检。

保留项：旧 variant-smoke 默认高度仍断言 44，而当前 CompactHeight 为 52；临时校正高度后又在 Pro 最小化断言失败，未保留探针修改。message-smoke 的后续 InputProbe 在“思考标志没有持续旋转”断言失败，不能报告完整模式/输入回归通过。本次专项只覆盖布局与模式返回，布局变换不写入动画时钟、请求或持久状态。
