# 四档机械卡点拉杆

2026-10-18，用户修订：仅保留前进一至四（low/medium/high/max），停止保持所选档位，图标停止旋转，拉杆左侧恢复发送箭头。2.0.19已正式安装并启动。

机械动作由先前连续阻尼跟随改为：短行程顶住卡点，越过阻力阈值后咬合下一档，短促落档和轻微回冲，松手锁在当前档。向相反方向有回差，卡点附近微动不反复切换；快速推过多个档位时，视觉逐个落槽。键盘上下/左右、Home/End及点击刻度仍可操作。旧P偏好读取为一档，新的选择只接受1–4；启动或停止任务均不修改偏好或拉杆位置。

`MechanicalThrottle`仅拥有机械行程和卡点状态，无WPF/文件/任务依赖；`ThinkingThrottle`将鼠标坐标转换成推杆行程，管理绘制和渲染订阅；`ThinkingPreferences`原子保存选择，失败不发布，控件回到保存值。MainWindow继续拥有任务、图标和发送按钮状态。沿用已上线网关的low/medium/high/max契约，无需修改或发布网关。

验证入口沿用`Aurora.AgentLoopChecks`及`--thinking-throttle-smoke`，正式候选使用`scripts/validate-permission-throttle-candidate.ps1`。旧P读取行为先出现预期失败，修正后172项逻辑检查通过，包括压住卡点、越阻切档、短促咬合/回冲、反向回差、快速连续档位、松手保持、卸载清理和旧偏好迁移；真实WPF18项通过，覆盖控件拖动入口、键盘、停止和完成后箭头/标志状态、Light/Pro及小窗口。新增`engagement-frames.json`及落档帧截图供检查运动过程。

直接调用链解耦复查：选择只由偏好发布；机械状态没有读取任务状态或保存数据；停止不进入机械位置重置；Render订阅在落槽完成、卸载时释放。此次边界复查通过。机械输入和渲染检查不等于本人实鼠主观手感验收。

源码d5a1a0e已按main队列合入并正常推送origin/main，main实际提交的172项检查通过。独立单文件候选八组验收97.95秒通过：native-tools、connection、message、approval、control-api、thinking-throttle、typing、input；拉杆18项，打字140项，另有输入160帧及关闭清理记录。落档逐帧记录展示先过冲、再小幅回冲，约121ms稳定落槽。截图已目检。

同一已验证候选经Stage交付并通过`install-client-candidate.ps1`更新到正式路径`C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，版本2.0.19+d5a1a0e，PID40508，进程响应、窗口可见通过。完整程序/用户数据备份及替换前后数据摘要一致；备份`client-install-3a2001f7fe7b4aec8f0513c269ec88a5`，与上一份2.0.18备份共同保留最近两份，安装40.15秒完成。未修改或发布服务器。

证据保存在主工作区`win/artifacts/throttle-detents-20261018/`：`candidate/validated.json`与其evidence目录、`local-install/local-install.json`及`backup-retention.json`。程序SHA-256为`268C5D4709B178EEE3592B9B2330450DC5B7EDAE1EB618A031802FE49A8EED41`；工作区/独立缓存清理回执为`cleanup.json`。原有不相关工作记录和网关运维文档修改保留。
