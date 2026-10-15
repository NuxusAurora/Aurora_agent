# 小组件优先上角排列

默认创建、更新及自动排列（未指定 anchor 或 wallpaper）优先左上、右上，随后向下沿边缘扩展；壁纸复杂度以有界软代价选择安静区域，不能仅因中间更平坦就放弃可用上角。保留20逻辑像素外边距、16逻辑像素组件间距，聊天/底栏/主体避让区域仍是硬约束。明确left/right/grid不变；手动移动和已有保存布局不会仅因启动而被重排。

入口：`src/ClearDesk.Core/WidgetLayout.cs`，由`Actions`创建/更新/排列调用。策略只计算不可变快照，不接触窗口、存储、账户或网关；整批预检、空间不足拒绝及撤销保持既有契约。

验证：`tests/ClearDesk.Checks/CreationChecks.cs`覆盖负坐标屏幕、双上角、第三张沿边向下、角落阻挡回退、壁纸中央安静、显式网格避让、空间不足与整批外部动作预检。运行：`rtk proxy dotnet run --project win/tests/ClearDesk.Checks --artifacts-path <任务独立缓存>/checks`。

2026-10-15：核心141项通过；独立单文件候选原生工具/连接/消息三项smoke通过。解耦复查通过：Actions、DesktopController与WindowsWallpaper调用契约保持，未新增可变共享状态、外部依赖或生命周期。核心检查验证位置及避让，尚未进行真实桌面多组件视觉验收。main提交、复验及正式安装状态在完成后补记。
