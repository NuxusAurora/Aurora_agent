# 小组件优先上角排列

默认创建、更新及自动排列（未指定 anchor 或 wallpaper）优先左上、右上，随后向下沿边缘扩展；壁纸复杂度以有界软代价选择安静区域，不能仅因中间更平坦就放弃可用上角。保留20逻辑像素外边距、16逻辑像素组件间距，聊天/底栏/主体避让区域仍是硬约束。明确left/right/grid不变；手动移动和已有保存布局不会仅因启动而被重排。

入口：`src/ClearDesk.Core/WidgetLayout.cs`，由`Actions`创建/更新/排列调用。策略只计算不可变快照，不接触窗口、存储、账户或网关；整批预检、空间不足拒绝及撤销保持既有契约。

验证：`tests/ClearDesk.Checks/CreationChecks.cs`覆盖负坐标屏幕、双上角、第三张沿边向下、角落阻挡回退、壁纸中央安静、显式网格避让、空间不足与整批外部动作预检。运行：`rtk proxy dotnet run --project win/tests/ClearDesk.Checks --artifacts-path <任务独立缓存>/checks`。

2026-10-15：源码`723df30`已在main并正常推送origin/main；main实际提交核心141项通过，最终独立单文件候选原生工具/连接/消息三项smoke通过（46.60秒）。解耦复查通过：Actions、DesktopController与WindowsWallpaper调用契约保持，未新增可变共享状态、外部依赖或生命周期。核心检查验证位置及避让，尚未进行真实桌面多组件视觉验收。其他任务在候选完成后继续修改源码，未将后续改动纳入本候选验收。

正式安装被安全停止：`install-client-candidate.ps1`在normal-exit阶段报`Could not normally close the identified official Aurora.`（当前正式进程无主窗口句柄）；`program_replaced=false`，未替换程序。没有强制结束进程或继续重试。候选及两轮smoke证据保存在`win/artifacts/widget-upper-corners/candidate-723df30/`，安装失败回执在同级`install-evidence/`。后续正常退出正式Aurora后，可用上述安装脚本以该候选目录作为DeliveryDirectory重新交付；现用客户端尚未应用本次布局修改。
