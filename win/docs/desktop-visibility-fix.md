# 桌面显示修复

日期：2026-10-12。范围：本机 Windows 11 26200、200% 缩放的桌面嵌入显示；Core、AI、音乐和持久化格式保持原有边界。

## 实际复现

- 用户反馈 Win+D 后完全看不到清桌，但仍能输入。之前 HWND 的可见样式和点命中不是像素可见的证明。
- 关闭 WPF AllowsTransparency、改用原生圆角区域后，用户上传截图显示一个圆角纯黑块，见 artifacts/evidence/desktop-visibility-fix/user-black-panel.png。
- 单独将 HwndTarget 设为 SoftwareOnly，用户确认仍是黑块。
- 原生只读查询：Progman HWND 66060、扩展样式 0x200080，包含 WS_EX_NOREDIRECTIONBITMAP；SHELLDLL_DefView HWND 66066、扩展样式 0x80000。现代桌面父级不使用普通重定向表面。相关定义见 [Microsoft 扩展窗口样式](https://learn.microsoft.com/en-us/windows/win32/winmsg/extended-window-styles)。
- 直接给不透明 WPF HWND 增加 WS_EX_LAYERED 后，SetLayeredWindowAttributes 返回错误 87，启动关闭，用户反馈又看不见。读取实际 EXE 的嵌入清单确认 Windows 10 兼容声明存在。[WPF HwndTarget 官方源码](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/InterOp/HwndTarget.cs) 的 WM_STYLECHANGING 明确移除不使用逐像素透明的窗口的 WS_EX_LAYERED；UpdateWindowSettings 同样维护此约束。这证明直接设置样式的方案不可用。原始错误保存在 direct-wpf-layer-error.txt。

## 最终适配及验收

DesktopLayer 创建本程序的原生 ClearDesk.DesktopHost 子窗口，父级为 Explorer。检测现代父级 NOREDIRECTIONBITMAP 后，**容器**启用 WS_EX_LAYERED 和 LWA_ALPHA=255 的不透明重定向；WPF 窗口关闭逐像素透明、使用 SoftwareOnly，并成为这个同进程容器的普通子窗口。WPF 不管理容器的样式，因此不会删除它的合成标记。旧桌面父级仍采用普通容器路径。圆角和外侧留白由容器的 SetWindowRgn 裁剪，保留原本浅色面板和唯一输入框。Alpha 的含义与调用约束见 [Microsoft SetLayeredWindowAttributes](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setlayeredwindowattributes)。

最终状态：修复完成并已重新打开正式程序。用户在 Win+D 后明确回复「浅色面板和文字正常，能输入」，这项实际观察才是桌面可见及输入通过的证据；记录在 user-confirmation.json。修复后未获得用户桌面截图，不把离屏预览当成完整桌面截图。

| 验收 | 结果 |
| --- | --- |
| Release 发布 | 最终源码发布成功，实际运行 artifacts/app/ClearDesk.exe |
| Core | 40 项检查通过；随后仅调整桌面适配和原生验收方法，Core 无改动 |
| 容器移动 | host-smoke.json：实际移动第二份歌词后，原生屏幕坐标与配置一致；验证全部三份组件原生边界 |
| 删除、撤销、清空 | host-smoke.json：删除小猫后原生容器已销毁，撤销重新创建，清空释放全部组件容器；检查发生于仍运行的进程中 |
| 配置恢复与绘制条件 | render.json：恢复两份歌词、一只小猫及入口，均正确使用原生容器、alpha=255、SoftwareOnly 和 DPI 圆角区域 |
| 正常关闭及取消清理 | close-smoke.json：真实 CLI 请求途中关闭等待取消/清理，退出码 0 |
| 真实桌面 | 用户确认 Win+D 后浅色、文字、输入正常；不再只依赖样式和点命中 |

证据集中于 artifacts/evidence/desktop-visibility-fix/，包含用户失败截图、原始错误、通过回执及实际 WPF 控件预览。生成文件不提交。修复后未再次执行完整真实 AI 复合指令测试，AI 规划、执行契约、LRC 和外部启动沿用第一单元既有证据；此次原生容器回归通过相同控制器执行创建/位置/删除/撤销。未通过 Computer Use 自动发送 Windows 快捷键，实际 Win+D 由用户操作。

## 解耦约定及复查

结论：通过本次 DesktopLayer → App/WidgetHost/原生探针的边界复查；真实桌面功能验收也已通过，二者证据独立。

- 显示兼容判断、原生容器创建/销毁、Win32 样式、软件渲染设置和圆角区域由 DesktopLayer 负责。调用方只传 WPF 窗口、位置和现有视觉的留白/半径；UI 不管理 shell 状态。Core/AI 不依赖新的 HWND 或绘制实现。
- 只操作本程序窗口，不改 Explorer 的样式、图标、壁纸或窗口层级。主入口由 Application 管理，组件由 WidgetHost 管理；挂载失败沿用关闭自身窗口的路径。
- 成功 SetWindowRgn 后句柄归 Windows；失败立即 DeleteObject；验证临时区域在 finally 释放。移动重新应用区域，系统释放被替换区域；WPF 关闭时销毁容器并移除跟踪。挂载失败恢复旧父级/样式后销毁容器，类窗口过程委托静态保活，类注册由进程拥有。实际删除/撤销/清空回归验证了容器生命周期。
- 原有 IPlanner/IWidgetHost/IExternalActions/IStateStore 契约和配置版本未变。软件绘制可能增加动画 CPU 使用，连续动画体验仍需实际评估；其他 Windows 版本、多屏和 Explorer 重启自动恢复仍未验收。
