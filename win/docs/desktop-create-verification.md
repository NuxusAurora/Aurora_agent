# 自编组件、壁纸与图片输入

2026-10-13，Windows Aurora 支持 `create_widget`、`update_widget`、`arrange_widgets`。AI 可编写自包含 HTML/CSS/JavaScript、SVG、Canvas 和交互；不是仅选择预设卡片。组件可见内容只保留标题与功能，不加入介绍、说明、副标题或 AI 标记。最多6个自编组件、桌面总数12；单组件160–800宽、100–800高，代码24000字符。

## 运行与能力

- 新增具名工具 `search_wallpapers`、`download_image`、`image_info`、`view_image`、`analyze_wallpaper`、`set_wallpaper`。新客户端通过 `desktop_creation_available` 声明能力；原生目录由13个扩展为19个。旧客户端未声明时继续13个工具，旧组件/动作的新增空字段不序列化。
- 搜索实际 Wallhaven SFW 来源，支持 anime/all、关键词、最低分辨率；下载PNG/JPEG最多20MiB/3200万像素，经平台完整解码后发布唯一图片与来源文件。固定 Wallhaven 服务使用用户已有系统代理，不传账号凭据/ Cookie、不跟随跳转；其他公共URL保持原来的直连、DNS复验和私网拒绝。网络/壁纸设置继续按次确认。
- `view_image` 即使图片在工具工作区也明确确认上传。真实像素经WPF缩为最长1280、JPEG最多128KiB；一请求最多4张，图片不写聊天或持久语义历史。网关以 `user.content` 的 `image_url` 数据块传给 DeepSeek；工具文字结果不含Base64。
- 用户最新指定两个档位均 `deepseek-flash`，light=`low`、pro=`max`，开启思考。max思考使用独立300秒供应商截止，其余90秒；取消仍立即传递。模型名不接受客户端指定，旧provider文件保留密钥且读取时规范化Flash；管理员页面只显示固定路由。新客户端工具续接用AES-GCM密文，绑定额度身份、请求、档位、revision和调用，进程重启后失效，不显示/持久化原始思考。旧工具协议保持原有无思考兼容；组件问答和当前客户端按新档位运行。
- 壁纸选择先看当前组件数量/实际大小/占屏比例，再下载、看图、分析裁剪和候选排列。WPF提供32×18像素细节图；Core优先低细节区，大组件先排，间距16，避开聊天/底栏实际可见区。模型看图后的 `avoid_areas` 最多8个屏幕逻辑矩形用于严格避开主体/脸部。空间不足在整批预检时拒绝；没有视觉输入时不冒充主体识别。
- WebView2独立来源和配置目录，仅渲染组件自己的HTML与内嵌资源；禁用宿主对象/消息、网络/跳转/iframe/下载/文件选择/设备权限。localStorage属于组件自身，更新标题会改变存储身份。窗口关闭释放浏览器与订阅，晚初始化不重新打开；加载或进程故障显示必要短反馈。
- 自编代码/尺寸保存在版本1 `desktop.json`，支持原组件撤销、更新和个人模板；浏览器交互数据独立位于 `widget-web/`。壁纸属于系统操作，不进入组件撤销。实时天气/系统数据仍需对应真实数据适配器；可运行离线组件不等于开放系统权限。壁纸可经现有Shell程序绘制，未接入图像生成模型。

## 证据

仅包含本次范围的隔离候选构建，不混入并发恢复/持续任务任务。Core137项、工具55项、网关289项（替换供应商）、历史代理15项通过；其中网关验证Flash low/max、真实图片数据块、用量结算、密文续接、防篡改和跨身份拒绝。Release、Windows完整包、Windows x64自包含单文件及Linux自包含网关构建通过。

真实Windows/Edge WebView2 Runtime验收16项：HTML交互、localStorage重建恢复、更新代码/尺寸/深色实际渲染、网络/文件能力阻止、像素细节图和当前组件大小分析、Windows壁纸设置读回及原壁纸恢复、真实公共二次元查询、真实下载和解码后的图片传输。合入已提交的任务栏避让后，两版各16项再次通过，任务栏两版各24项通过。控件提供默认清晰前景/背景色，深色下按钮文字对比已补充实际浏览器断言。PNG已人工检查，最终预览只含标题、计数和按钮，无滚动条或说明。

保留证据在 `artifacts/desktop-create-verification/`：`core.txt`、`tools.json`、`gateway.json`、`desktop.json`、`taskbar.json`、`custom-widget.png`、`custom-widget-dark.png`、`deployment.json`；生成证据不提交。测试目录使用独立账户/存储；没有修改用户现有组件或保留测试壁纸。

公共下载复验曾有一次工具失败，原探针未保留响应，原因未确定；补充下载结果记录后后续完整包/单文件复验成功。外部来源可用性不保证，失败按真实工具结果报告，不继续宣称下载成功。

最新服务器 `/health` 为 `provider_configured=true`。通过已保存的DPAPI登录连接，上传本任务生成的测试组件截图（没有私人桌面图片）：真实Flash-light/low与Flash-pro/max均从图中读出“专注计数”和“完成一次”，返回有效create_widget及独立HTML/JS。两份模型文档在独立配置目录和现用客户端实际WebView2程序集运行，只显示三项功能内容、点击计数1→2，浅/深实际PNG已检查。首次pro请求超过原90秒截止；改为独立300秒并通过289项回归后，真实pro成功（11244 Token）。两个真实结果/计划/预览保存为real-provider.json、real-render.json、light-plan.json、pro-plan.json、light-widget.png、pro-widget.png。验证有真实供应商用量；未修改用户组件或执行模型的其他系统动作。完整自主选壁纸与主体避让、多屏实桌效果仍待用户请求时验收。

## 解耦复查

结论：通过（本次调用链），保留完整自主壁纸流程和多屏适配的验收限制。Core仅拥有有界文档、状态、模板与纯几何，不依赖WPF/Win32/HTTP；布局图和保留区由App只读注入，主体矩形经Core有界校验。WebView2不接工具或账号对象。Tools仅经 `IWallpaperAdapter` 访问解码/看图缩略图/系统壁纸，HTTP替换入口独立；不写组件状态。Protocol只拥有可空有界数据和目录，网关拥有路由、供应商密钥、额度和续接密钥；Planner只持有请求内图片/续接，持久语义历史不接图像。检查最终diff、直接调用方、拒绝/取消/下载清理、窗口关闭/晚初始化和壁纸失败恢复路径；功能通过与本结论分别记录。

当前自动布局使用主屏逻辑工作区，当前壁纸图以首个有效监视器壁纸生成参考；多显示器不同壁纸/不同DPI、span组合、HDR颜色和超大图片仅有边界校验，未作视觉验收。像素细节不是语义识别，主体区域是否识别正确需要真实壁纸与用户布局实测。

## 复现

从 `win/` 运行：

```powershell
dotnet run --project tests/ClearDesk.Checks -c Release
dotnet run --project tests/Aurora.ToolChecks -c Release -- C:/Temp/aurora-tools-checks
dotnet run --project tests/ClearDesk.GatewayChecks -c Release -- C:/Temp/aurora-gateway-checks
artifacts/exe/Aurora.exe --desktop-create-smoke C:/Temp/aurora-desktop-create
```

最后一个命令用独立组件数据，真实查询/下载、短暂更换并恢复当前壁纸；联网需要已有可用连接。源：Core的Contracts/Actions/WidgetLayout/DesktopLooks、Desktop的CustomWidgetView/WindowsWallpaper/DesktopCreationProbe/App、Tools的WallpaperTools/NativeToolRuntime、Protocol的LocalTools/NativeToolCatalog/GatewayProtocol，以及Gateway的GatewayEngine/ProviderContinuation/ProviderSettings/GatewayPrompt。

最新网关发布为 `/opt/aurora-gateway/releases/aurora-gateway-desktop-create-20261013-max`，active/health正常；此前发布保留回退。现用客户端由任务栏平滑任务在保留本功能的基础上更新，47348运行，两个真实生成文档也已使用现用程序集复验；最新客户端发布证据引用 `artifacts/evidence/taskbar-avoidance/final/deployment.json`。
