# 登录窗口标题栏与图标 · 2026-10-13

Windows登录窗口的白色系统标题栏改为44逻辑像素高的深灰品牌标题栏，使用现有Aurora六边形与三个角块。角块12秒旋转一圈，中央六边形固定；关闭按钮有悬停、按下及键盘焦点状态。沿用系统字体、原深色表单及必要标签，没有增加说明文案。采用ios-hig-design的清晰层级与克制色彩、avoid-ai-design的app-component局部调整；实际原生窗口、100%/150%/200%渲染与40帧角块动效已检查。

## 源码与运行

- `src/ClearDesk.Desktop/GatewayConnectionWindow.xaml`：WindowChrome保留系统拖动/菜单命中，自定义关闭控件可点击；静态中心和独立角块Transform。
- `GatewayConnectionWindow.xaml.cs`：窗口拥有WPF旋转Clock和系统动画设置订阅；隐藏/关闭/减少动画停转，关闭解除订阅，晚派发回调检查closed。顶部关闭走原Close取消清理；底部取消登录保持原行为。窗口总高度增加15逻辑像素，补偿新标题栏空间。
- `Assets/AuroraBrand.xaml`：与桌面品牌一致的共享几何；`Assets/Aurora.ico`含16/20/24/32/40/48/64/128/256九个尺寸，项目ApplicationIcon及窗口Icon均使用它。
- `scripts/New-AuroraIcon.ps1`：从品牌矢量重建ICO；`GatewayConnectionProbe`和`LoginChromeProbe`复验原生命中、动效生命周期及账号/key流程。

独立完整候选为`artifacts/login-chrome/app/Aurora.exe`，依赖需保持在同一文件夹。没有替换其他发布任务占用的正式`artifacts/app`或`artifacts/exe`，没有修改服务器、Mac或个人登录配置。验证结果对应已提交基线`72aa1f1`加本次八个源码/素材路径，源与包摘要在`artifacts/login-chrome/source-manifest.json`及`delivery-manifest.json`。共享源码随后有其他任务改动，本候选没有混入这些未完成改动。

从Git根目录执行；完整共享源码有其他任务未完工时，应从已提交基线和本任务路径建立独立快照：

```powershell
rtk proxy powershell -NoProfile -STA -File win/scripts/New-AuroraIcon.ps1
rtk proxy dotnet publish win/src/ClearDesk.Desktop/ClearDesk.Desktop.csproj -c Release --artifacts-path <独立build目录> -o <独立app目录> --nologo -p:DebugType=None -p:DebugSymbols=false
rtk proxy <独立app目录>/Aurora.exe --connection-smoke <全新证据目录>
```

## 验证与边界

独立Release发布通过，40项WPF检查通过（原33项账号/key流程，加7项标题栏/动画检查）。实际系统缩放200%，原生截图确认无白条、圆角正常；100%/150%/200%渲染文字与关闭图标清晰，输入区完整。动效预览为`evidence/title-motion.gif`，完整原生窗口为`evidence/login-native.png`；已查看不同转角的图像，中央固定、角块连续旋转。原生WM_NCHITTEST确认标题区域HTCAPTION、关闭与登录控件HTCLIENT。隐藏移除Clock、重新显示恢复Clock、顶部关闭同时取消浏览器授权，晚响应不覆盖已保存配置；原DPAPI保存、失败保留、key取消及退出保持。ICO目录及九个PNG帧结构验证通过。

**解耦复查通过（本次登录标题栏与直接调用链）**：复查最终diff、MainWindow.GatewayConnection的打开/关闭/候选保存调用，以及窗口事件、Clock、设置订阅和取消源清理。显示动效只写本窗口角块Transform，无输入内容、账号、档位、模型或持久状态依赖；品牌资源单向被显示层和图标生成器使用，Core/Protocol/网关与审批边界没有变更。动画设置回调在关闭后不再发布。标题关闭复用原取消路径，没有新网络/计时器或共享管理器。

**保留项**：实际系统当前允许动画；没有改动全局设置去实测用户切换“减少动画”，该分支按现有系统设置及代码检查。缩放100%/150%为WPF渲染验证，实机原生缩放为200%。登录回传由既有探针注入，无真实账号密码、供应商调用或费用。正式版本由正在进行的统一发布任务接入本次已提交源码；本轮交付的是独立候选。
