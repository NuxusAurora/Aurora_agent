# 完全访问与舰船思考拉杆

2026-10-18，Windows 2.0.18。客户端权限菜单增加「完全访问」，输入框右侧增加五档金属拉杆，并联动正在执行任务的标志转速。

## 行为与入口

权限菜单仍保留逐次确认、一键批准。完全访问仅由本人本机选择、仅当前运行有效，关闭后恢复逐次确认。它自动批准已授权任务内的工具分类与未知脚本；路径、凭据、身份、参数、取消与超时验证保持，不提升系统权限。选择完全访问时会关闭尚未完成的确认并继续原操作；已经拒绝的操作不重放。控制API只能读取模式，模型不能修改权限。

拉杆从下至上：P/off、前进一/low、前进二/medium、前进三/high、前进四/max。鼠标拖动/点击刻度可切换，方向键、Home/End也可切换。阻尼跟随、卡档与停泊均由控件处理。空闲显示P，不覆盖保存的选择；启动任务恢复上次档位。主动选P保存off，重启也保留。标志平均速度依次为0/45/90/150/240度每秒，保留原呼吸节奏，换挡平滑加减速；系统关闭动画时采用静止呈现。

偏好文件 `thinking-gear.txt` 只保存0–4，保存成功才发布选择。Planner每一模型轮读取偏好；已发出的请求不能中途改变，下一轮使用新档位。网关验证、按当次请求覆盖并返回请求/实际等级，不改管理员全局路由。未发送字段的旧客户端保留原行为；新客户端拒绝无回执的旧网关，故正式安装前需要配套网关更新。

显式思考档位同时声明当前客户端能携带密封续接；这项能力与桌面组件创作权限分离。实际Pro不声明桌面创作，仍可按档位思考并在工具轮次间完整续接，旧客户端兼容判断保持。

DeepSeek medium按[官方思考模式映射](https://api-docs.deepseek.com/guides/thinking_mode/)使用high，P发送thinking.disabled；其余格式使用配置中允许的原始等级，不支持时明确拒绝、不静默降级。续接仍绑定账号、上游、密钥、模型、格式与管理员路由，允许客户端在工具轮次间换挡，不泄露跨供应商思考内容。

## 源码与复验

`ToolApprovalPolicy`拥有权限状态，`MainWindow.ToolApproval`拥有菜单。`ThinkingPreferences`拥有选择，`ThinkingThrottle`拥有输入/阻尼与卸载清理，`MainWindow.ThinkingThrottle`拥有标志运动；Planner只读委托不访问WPF，GatewayProtocol/Engine拥有封闭请求和供应商映射。

```powershell
rtk proxy dotnet run --project win/tests/Aurora.ToolChecks -c Release -- --full-access <独立目录>
rtk proxy dotnet run --project win/tests/Aurora.AgentLoopChecks -c Release -- <独立目录>
rtk proxy dotnet run --project win/tests/ClearDesk.GatewayChecks -c Release -- --thinking <独立目录>
rtk proxy powershell -NoProfile -File win/scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <候选目录> -ValidationScript win/scripts/validate-permission-throttle-candidate.ps1
```

专项验证器包含既有native-tools/connection/message和approval/control-api/thinking-throttle/typing/input验收。新拉杆探针使用隔离数据，检查真实WPF帧、键盘换挡、任务启动/取消、转速、停泊、Light/Pro及小窗口布局，截图已目检。鼠标拖动由控件输入链实现，未声称人工实鼠验收。单文件探针关闭平板枚举仅作用于其独立测试进程。

## 当前证据与直接链复查

证据保存主工作区 `win/artifacts/full-access-20261018/`。工作分支Release零警告错误；main合并后工具253项、AgentLoop159项通过，Gateway既有全套464项通过；思考专项15项包括实际Pro能力组合及HTTP回执。单文件客户端候选`candidate-final`（2.0.18+142b4e2）八组验收98.12秒通过：native-tools、connection、message、approval、control-api、thinking-throttle、typing、input；其中拉杆14项、审批27项、API27项、打字140项，另有160帧输入动画与关闭清理证据。危险样本只做策略分类，没有执行破坏命令。

正式候选首先发现Light输入在开合时偏移及三字短输入被挤成溢出，已通过底部锚定、缩窄Light拉杆和保留长输入自适应修正，消息开合/长输入/滚动检查通过。审批专项的外部读取夹具不能放在受保护的程序目录；验证器改为唯一临时目录运行并仅复制证据回来，27项单文件审批通过，没有放宽生产路径保护。

打字动效正确入口为`--typing-smoke`，最初误用`--typing-motion-smoke`的退出结果作废；验证器已更正入口并检查每组结果文件、通过标记及退出码。正确单文件探针140项与关闭清理通过，证据为`singlefile-typing-real/typing-smoke.json`及`typing-close.json`。

主代理已对直接diff/调用方复查：权限、偏好、视图和网关无反向依赖；保存失败不发布，关闭/取消/卸载释放渲染和等待，API无权限setter，管理员路由未被写入。解耦通过；供应商真实推理质量和鼠标手感仍需本人体验，技术/截图证据不等于主观手感验收。

## 交付状态

用户已明确授权发布配套网关并完成本机安装；客户端候选已全项验证，配套网关正在完成main复验及源码正常推送。尚未安装本机或部署服务器。
