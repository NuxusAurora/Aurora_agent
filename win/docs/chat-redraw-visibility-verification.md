# 聊天栏重绘与可见性 · 2026-10-12

用户在260ms开合动画后仍看到闪烁，并指出重绘导致。继续检查旧版实际原生窗口事件，一次展开有7个`WM_SIZE`回调发现桌面容器不可见，且`SysSetRedraw`同时存在。基线失败回执在`artifacts/evidence/chat-redraw/baseline-visibility/`，错误明确报告暂停重绘删除了`WS_VISIBLE`。

[Windows的WM_SETREDRAW文档](https://learn.microsoft.com/en-us/windows/win32/gdi/wm-setredraw)说明：由DefWindowProc处理FALSE时会删除WS_VISIBLE，TRUE时再添加。旧代码每帧关闭/恢复这个开关，因而反复改变原生可见状态。该证据定位了可见状态抖动；旧版“尺寸同步无暴露”检查没有检查这一点，不能证明无闪烁。

## 实现与兼容

主入口初始化时一次分配至多440逻辑高度，WPF内容底部对齐。MainWindow拥有`PresentedHeight`和260ms缓入缓出，快速反向从正在显示的高度衔接；完成时采用准确目标值。每帧更新`ChatSurface`，然后通过App注入的单参数回调调用`DesktopLayer.Reveal`，只替换下沿固定的圆角窗口区域；不缩放、定位、隐藏HWND，也不发送WM_SETREDRAW。减少动画、收起结束再隐藏记录和禁止收起中的记录命中保持。

窗口区域之外由Windows排除绘制和命中；[SetWindowRgn文档](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowrgn)规定设置成功后区域归系统所有。失败立即释放本次区域，关闭销毁原生容器。普通组件/底栏不启用视口参数，沿用原来的挂载和定位。`VisibleBounds`返回显示高度供已有图标/底栏避让，避免预分配空间占据桌面布局；探针截图通过`CapturePanel`裁出实际显示内容。

## 实际验证

最终候选从已提交网关基线`e279f38`隔离构建，仅加入本任务12个源码/测试文件；保留聊天持久化和网关适配器。正在进行的软件发现及网关管理员改动未编入。源码摘要见`artifacts/evidence/chat-redraw/final/source-hashes.json`。

| 检查 | 结果与证据 |
| --- | --- |
| Release发布 | 通过，`artifacts/chat-redraw-app` |
| 原生开合视口 | 93次检查，HWND大小/位置恒定、始终可见、重绘一直启用，0尺寸事件、0隐藏；实际区域上沿与PresentedHeight对应、下沿固定、区域外点排除；`final/message-smoke/viewport-frames.json` |
| 动画及聊天 | 展开8/收起9个不同中间高度；首帧输入固定、快速反向、全文/长输入编辑、草稿、旧记录滚动、思考优先、失败及取消均通过；`message-expand.json` |
| 生命周期和兼容 | 活动高度/提示/角块同时关闭、原有160帧标志动画、light/pro切换和关闭通过；`final/message-close-smoke/active-close.json`、`final/message-smoke/input/`、`final/variant-smoke/` |
| 独立契约检查 | 15项RepairChecks、8项持久化检查、42项模拟供应商GatewayChecks通过；数据分别保存在`final/repair-data`、`persistence-data`、`gateway-data`，摘要为`validation-summary.json`；模拟网关不证明真实供应商调用 |

实际WPF帧已检查，保留系统字体、深色层级、紧凑圆角和输入下沿，没有增加产品状态内容。`final/chat-redraw.gif`来自36个真实控件帧，采用采样时间间隔，末帧增加停留便于查看。它不包含Explorer合成，原生区域和可见样式另由上述Windows检查核实。完整桌面逐帧像素与真实鼠标观感未验证，不能据此宣称所有合成闪烁已消失。减少动画分支进行源码审查，没有修改用户Windows设置。

## 正式运行

正常关闭正式PID32796。替换脚本第一次因PowerShell将File.Replace的null备用路径转为空路径而停止，未替换文件；改用明确备用路径后继续。正式Aurora.dll、deps及新增协议DLL与最终候选摘要一致，Core保持`1DEDCC926F37EE609C6C960B2525BB7F959EE0CC1652508131396B468F17472B`。重启PID7296，192DPI下主窗口和桌面容器都是720×880物理分配，收起可见逻辑360×44，圆角区域纵向804..868，窗口可见且重绘启用。完整回执为`final/runtime-package.json`，Aurora.dll SHA256为`0CECC29C6A8F0C1E5743E1F69E425195C85C30940EF2A807DC4153F46A123D0F`。正式输出已释放。

## 解耦复查

通过，范围为本次显示高度→App组合→DesktopLayer视口和两个原有避让调用方。MainWindow独立拥有开合状态/时钟，平台层只接收显示高度并拥有原生区域；没有平台层反向修改WPF布局、Core/WPF引用或新的持久状态。关闭释放回调和计时器，旧Tick的sender检查阻止迟发，正常完成和异常停止计时器；区域成功/失败及原生窗口关闭的所有权明确。普通窗口默认无视口，Core、AI权限、聊天和规划持久化格式不变。证据为最终diff、直接调用方复查、活动关闭及窗口区域检查；功能测试结果与此边界检查分别成立。

## 复现

使用全新独立目录，三个探针串行运行，不调用真实AI、不整理图标、不发送鼠标或Win+D：

```powershell
rtk proxy ./artifacts/chat-redraw-app/Aurora.exe --message-smoke artifacts/evidence/chat-redraw/<新目录>/message
rtk proxy ./artifacts/chat-redraw-app/Aurora.exe --message-close-smoke artifacts/evidence/chat-redraw/<新目录>/close
rtk proxy ./artifacts/chat-redraw-app/Aurora.exe --variant-smoke artifacts/evidence/chat-redraw/<新目录>/variant
```

探针互斥量按独立输出目录区分，正式实例可继续运行；产品互斥量保持原名。历史[高度动画验证](chat-expansion-motion-verification.md)及[重绘批次验证](chat-flicker-verification.md)保留原始结果，当前实现以本页为准。
