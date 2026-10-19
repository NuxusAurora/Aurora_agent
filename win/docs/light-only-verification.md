# Windows Light 单一客户端（2.0.26）

用户2026-10-19要求删除Pro功能及相关构建、代码。Windows仅提供Light：移除模式切换/首次说明、大窗口/项目侧栏/独立项目会话、Office/PDF工作执行模块、思考拉杆/声音/贴图以及专用测试和脚本。删除`Aurora.Work`及OpenXML、ClosedXML、PdfPig的客户端依赖链。

Light继续使用`ClearDesk/light/`下的历史、草稿、规划记录和记忆；应用根账号、设置、恢复数据及旧`pro/`用户文件保留。旧`agent-variant.txt`不读取、不迁移。Mac源码及共享网关对旧客户端的协议兼容不在本次删除范围。

## 源码与入口

- `MainWindow.LightLayout.cs`、`MainWindow.Account.cs`和`MainWindow.Draft.cs`分别拥有Light布局、头像菜单和草稿；不再通过Pro项目会话绑定。
- `GatewayPlanner`仅发送`light`请求；`NativeToolRuntime`不再创建或执行Office工作运行时。Light文件、终端、网络、图片、浏览器与桌面能力继续经过原审批/路径/取消契约。
- 本机API不再注册项目、Pro会话、切换模式或模式说明操作，schema只公布`light`，HTTP和执行边界均拒绝旧目标。Python客户端同步收敛。
- `MainWindow.Thinking.cs`保留Light原有固定转速/呼吸/同向停止；删除档位偏好、机械拉杆和反馈依赖。
- 初始`ChatSurface.Height`由32改为40，与52高紧凑视口扣除12边距一致，避免首次展开时输入行跳8个DIP。输入探针按实际经过时间检查240ms停止过渡，不假定繁忙Dispatcher必能观察第一帧。

## 复验

使用独立任务输出，不覆盖正式或服务器产物：

```powershell
rtk dotnet run --project win/tests/Aurora.AgentLoopChecks -c Release --artifacts-path <独立缓存>/checks-build -- <独立缓存>/checks
rtk dotnet run --project win/tests/Aurora.ToolChecks -c Release --artifacts-path <独立缓存>/tools-build -- <独立缓存>/tools
rtk dotnet run --project win/tests/Aurora.ControlApiChecks -c Release --artifacts-path <独立缓存>/api-build -- <独立缓存>/api
rtk proxy powershell -NoProfile -File win/scripts/publish.ps1 -OutputDirectory <独立候选> -ArtifactsPath <独立缓存>/release-build
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <独立候选> -ValidationScript win/scripts/validate-light-only-candidate.ps1
```

`--light-only-smoke <独立目录>`检查旧Pro偏好/数据保留、Light历史/草稿/布局、程序集类型与依赖、API目录/目标拒绝及Light网关请求。候选脚本另覆盖原生工具、连接、消息/输入、API、快捷更新、任务统计、菜单、打字、启动、审批和额度。

当前开发编译零错误/警告；160项任务循环、251项原生工具、29项API合同及Light专项通过。最终main候选、实际安装和包体变化待本次交付回执更新，不以开发检查代替正式验收。

## 解耦约定与复查

职责继续由现有组合层、Planner、工具执行器及WPF视图拥有；删除Pro后，Light账号菜单、草稿、消息、取消、窗口和工具资源不引用被删模块。共享Protocol仅保留旧客户端/Mac的线协议和工具schema，不持有Office执行器或依赖Office库。结构复查与最终验证结果在交付完成后补齐。
