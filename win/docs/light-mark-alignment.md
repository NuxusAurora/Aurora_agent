# Light 标志居中（2026-10-15）

MainWindow.xaml / MainWindow.ProLayout.cs 将标志按钮垂直居中。Light 三角图形的实际范围为 y=1…23.5，32 单位画布下半部留白较大；在 Viewbox 的旋转变换之后补偿 3.28125 个显示单位，保持内部旋转中心。Pro 偏移为零，不修改账号、历史、窗口尺寸或动画状态。

专项入口：`Aurora.exe --light-mark-smoke <独立目录>`。实际检查收起、展开、Pro 返回 Light 的图形边界中心与输入行中心一致，以及 Pro 零偏移；保存 PNG 和 summary.json。2026-10-15 独立候选构建和专项通过，收起/展开截图已目检。

保留项：旧 variant-smoke 默认高度仍断言 44，而当前 CompactHeight 为 52；临时校正高度后又在 Pro 最小化断言失败，未保留探针修改。message-smoke 的后续 InputProbe 在“思考标志没有持续旋转”断言失败，不能报告完整模式/输入回归通过。本次专项只覆盖布局与模式返回，布局变换不写入动画时钟、请求或持久状态。

## 持续旋转断言修复（2026-10-15）

用户要求继续排查后，旧失败样本的160帧包含99张不同画面；带时钟诊断的独立复验显示时钟保持Active，角度、缩放均连续变化，完整message-smoke通过。旧断言只判断末尾角度是否与起点不等，整圈同相位采样会误报停转。确定性反例为`0,90,180,270,0,90,180,270,0`：实际向前720度，旧首尾比较却失败。

InputProbe改为累积相邻采样的有向角位移并要求向前至少720度；保留160帧、缩放周期、速度变化、收尾、取消和退出清理检查，额外覆盖整圈同角度、停转、反转三组样本。`thinking-frames.json`在断言前保存，后续失败可直接检查采样。运行入口仍为`--message-smoke <独立目录>`；实际应用动画、Light居中和数据格式不变。

解耦复查：通过，仅InputProbe及其现有message验收调用链。新增计算为无状态纯函数；采样文件仅写入显式验收输出目录，正常运行无新依赖、反射、时钟控制或事件订阅。功能验收结果见`artifacts/thinking-animation`，旧variant-smoke保留项不在本次范围。

## 模式验收契约同步（2026-10-15）

用户要求继续处理剩余模式断言。来源提交`1c0d053`及[头像与点击契约](avatar-layout-verification.md)已将Light高度从44改为52、输入行改为36，并把Pro标志从最小化改为独立720ms旋转；旧AgentVariantProbe未同步。正式客户端的旧探针复现高度失败，前次仅校正高度后的Pro断言失败证据也保留在`artifacts/light-mark-center`。

AgentVariantProbe现明确验收52/36尺寸、点击Pro标志不改变窗口/聊天且确有旋转、结束释放ProClickRotation、原生SystemCommands.MinimizeWindow保持模式/草稿/历史、切换途中点击不叠加旋转。原有3/6角块、持久化、快速反向、减少动画、请求禁用、同步缩放、取消、托盘恢复及关闭清理检查保留。完整`--variant-smoke`和`--light-mark-smoke`已通过；JSON/PNG证据在`artifacts/variant-contract`。上文两项旧variant-smoke保留项已解决。

解耦复查通过：仅验收代码及契约文档变化；探针使用既有点击事件和原生窗口命令，生产窗口、动画时钟、偏好保存及资源生命周期未改动。Clean检查补充独立Pro点击旋转，防止模式/退出清理漏检；无新运行时依赖。
