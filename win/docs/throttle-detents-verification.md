# 四档机械卡点拉杆

## 当前修订：2.0.22

2026-10-18用户要求过半换档、拉杆左侧增加收起/展开按钮，并确认每个对话独立思考强度。MechanicalThrottle在超过相邻档距50%时切换，上下对称；恰好中点保持当前档。保留原咬合、回冲、音效、键盘和停止行为。

左侧小箭头折叠拉杆并释放宽度，保留展开入口；折叠仅是本次窗口状态，不修改强度或中断任务，Light隐藏整个区域。每个Pro ConversationSession拥有自己的ThinkingPreferences，文件位于原会话目录thinking-gear.txt，默认high；切换恢复对应文字、背景和填色。自定义强度的空对话保留注册。App给Pro Planner的委托只读所属session，后台对话不读取当前选中或Light的全局档位。Light维持自己的原偏好，保存失败继续沿用原原子回退。

阈值回归先在旧0.92实现出现预期失败；修改后198项逻辑检查通过，含三个中点的上下/精确边界、双会话并发强度、独立重载与默认隔离。Release构建零警告错误；WPF拉杆/项目探针覆盖收起宽度、音效释放、切换与重开恢复，截图已目检。旧项目探针曾用HasAnimatedProperties判断思考转动，与现有逐帧GearSpinFrame实现不符，已改为检查实际正转角度和非零转速，保留可观察运动要求。拉杆固定比例检查曾在回冲未结束（位置3.028、IsAnimating=true）时采样，改为至多2秒等待实际落档完成，仍要求正确比例；没有修改产品动画。

本次正式候选专项入口为scripts/validate-throttle-conversations-candidate.ps1，验证thinking-throttle与project两条Pro控件/会话链路。先前扩展全套中的Light消息提示与打字入口的Light停止动效检查，在新候选和未修改2.0.21候选均出现相同失败：hint时钟存在但两次采样角度均为0；Light停止仍停在6度并保留时钟。两版均复现，原因尚未确定。保留失败，未修改Light动画或这些旧探针，也不声称完整旧动效套件通过；本次专项与198项逻辑验证只覆盖中点换档、收起/展开、Pro停止/发送状态、会话隔离/切换/并发/重载等直接调用链。

直接调用链解耦复查通过：机械阈值仅在模型，档位持久化仅在会话偏好，App只组装所属会话的只读委托；视图经ActiveThinkingPreferences消费当前会话。折叠状态局限窗口，不写模型/会话；隐藏/卸载继续停止反馈与释放声音，无新增定时器或事件订阅。低渲染频率下每帧dt上限0.05秒会延长动画墙钟时间；探针对落档和空闲回转改用有期限的实际状态等待，不放宽最终静止、颜色比例或声音次数。

产品核心提交fb683b3已按队列合入main并通过198项逻辑；后续仅探针、验证器与文档修订，逻辑证据保持有效。最终载荷源码16be9a4在main实际构建零警告错误、拉杆86/项目66通过，单文件candidate-final同样两组专项33.02秒通过。成功证据为candidate-final/validated.json及evidence/6fbf643760f6474a9117ddf6a1787a7e。原完整套件与打字套件的已知失败不计通过，原始新/旧候选对照保留initial-diagnostics/和candidate-final/evidence/中的失败组。

同一已验证候选Stage后通过install-client-candidate.ps1安装到C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe并启动，版本2.0.22+16be9a4，PID23476；窗口可见、响应通过。完整程序和ClearDesk备份、替换前后与启动前数据摘要一致，安装46.28秒。按既有安装策略仅保留完整备份client-install-d9319e1b9fb54627820dbdde5afc004b与client-install-f3fac5bb19bb4669baf2c4090427c37f，清理更旧824747c9b84247dd82a9480ca6a16e35。未部署服务器或改动Mac。

证据根win/artifacts/throttle-midpoint-20261018包含main-verification.json、main-ui-*、initial-diagnostics/、candidate-final/、local-install/local-install.json及backup-retention.json。最终SHA-256为83FF349D341FABB27F745783858A86794847962B34893B50464E4F0E25D42554。候选生成后仅验证器/文档变化，复用同一载荷，没有再次打包。源码同步和任务工作树/缓存清理分别见completion.json、cleanup.json。

## 2.0.21交付历史

2026-10-18用户追加黑金参考图，并明确移除左侧图片、只保留条；风景改为对应档位的背景。顶部固定显示low/medium/high/ultra，分别使用绿谷、蓝色山湖、金色山城和红色火山背景及绿/蓝/金/红填色。右栏缩至100px，背景不参与聊天内容；Light仍隐藏。握把保持黑金材质，中心宝石与档位同色。

轨道只在握把下方填色，上方保持空黑槽；填色高度跟随真实机械行程。四档对应25%/50%/75%/100%，medium为下半条蓝，ultra为整条红。顶部文字独立于轨道，短窗口按原始比例缩小握把。保留机械阻力、卡点/音效、标志转速及停止保持档位；ultra只是最高档显示名，ThinkingPreferences仍保存1–4并使用原low/medium/high/max契约，不改网关。

源码入口为ThinkingThrottle.xaml/.cs、ThinkingThrottleProbe.cs和MainWindow.ProLayout.cs，素材为src/ClearDesk.Desktop/Assets/Throttle/。复验仍用--thinking-throttle-smoke或scripts/validate-permission-throttle-candidate.ps1。工作分支构建零警告错误，178项逻辑、79项真实WPF拉杆检查通过；截图已目检，含半蓝/全红、四套背景、顶部文字及短窗口。

直接调用链解耦复查通过：视图拥有显示名、裁图和颜色，机械模型/偏好/网关保持原职责；每实例独立笔刷，背景只有本地打包资源，不新增存储、网络、计时器或订阅。原有渲染和音效清理继续覆盖隐藏/卸载。

源码ea4a03c已通过队列合入main，main实际提交构建零警告错误、178项逻辑和79项WPF拉杆检查通过。独立单文件候选八组验收99.64秒通过：native-tools、connection、message、approval、control-api、thinking-throttle、typing、input，拉杆79项。四档背景、半蓝/全红和短窗口握把比例均已目检。第一次验收的typing/pro-stop在52ms时窗口失焦，focused=false、速度立即清零而被自然减速断言拒绝；保留该失败证据。同一候选未修改，重跑八组全通过，没有放宽断言或修改停止逻辑。

同一候选已Stage并通过install-client-candidate.ps1安装到C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe，正式版本2.0.21+ea4a03c，PID36284，窗口可见、进程响应通过。完整程序/数据备份和替换前后数据摘要一致；安装40.24秒。仅保留最近两份完整备份client-install-f3fac5bb19bb4669baf2c4090427c37f与client-install-824747c9b84247dd82a9480ca6a16e35，按既有策略删除较旧3a2001f7fe7b4aec8f0513c269ec88a5。未改网关/Mac或执行服务器发布。

证据根win/artifacts/throttle-colors-20261018：main-verification.json、main-ui/、candidate/validated.json及evidence/772109dc521b4cfcbd5d40cfed74dbf8、local-install/local-install.json和backup-retention.json；初次失焦记录为evidence/80b4d7318cb54122a39eef99264098c0/typing/pro-stop-frames.json。最终SHA-256为39268D71E32396A4A620E6D25E637B85825BD9C1848D29328D747FA1BDCD011B。工作区/缓存清理和源码同步状态以同目录completion.json与cleanup.json为准。机械手感和硬件音色仍由本人实际体验判断。

## 2.0.20交付历史

2026-10-18用户追加：拉杆放到Pro右侧独立区域，纵向占满可用高度；Light隐藏且不占位。按用户参考图制作金属长柄、横握把、轴承、矩形齿槽、铆钉和琥珀档位灯，采用WPF矢量几何/渐变/磨损笔刷。四档均匀分布，刻度为横向灯条；窄Pro窗口折叠侧栏以保留聊天宽度。轨道随窗口高度伸缩，完整行程可在可见端点内到达四档，不要求拖出屏幕。保留1–4（low/medium/high/max）、停止保持档位和恢复发送箭头。

推杆需要越过接近完整档距的阻力卡点（0.92档，原来0.62档），行程随轨道长度适配；压缩行程减小至0.10档，先蓄力、末段快速落槽、轻微回冲。轻点刻度仅聚焦；方向键一次一档，忽略长按连发，Home/End保留。快速多档逐齿咬合。

MechanicalThrottle在45ms咬合边界只发一次Engaged事件，由ThinkingThrottle同帧绘制/播放/通知标志。音效为本地合成80ms PCM咔哒声，含齿碰、锁扣和短金属衰减；GearEngagementSound预载并固定内存，异步提交Windows播放，禁止默认系统提示音回退。隐藏/卸载先停止播放再释放。落档回调无文件读取、下载或合成。

空闲落档时整个标志按45/90/150/240度每秒转过一个对称角后停；运行中在每个实际咬合点立即切换转速。独立GearFeedbackRotation不接管打字/模式/任务状态；启动/停止、隐藏/关闭释放反馈渲染订阅。偏好先保存再接受，初始化、重复同步、保存回退和卸载无误音。

直接调用链解耦复查通过：机械模型不依赖WPF/音频/存储，音频不依赖任务/档位，窗口仅消费咬合通知。原行为的近整档推进行程先出现预期失败；修改后178项逻辑检查通过，含强卡点、声音事件时序/次数、逐档及反向咬合、回退/卸载静音、PCM头/起音/时长/余量。真实WPF专项58项通过，已验证Pro全高、Light隐藏、窄窗口及同回调转速/原生播放成功计数。逐帧证据显示越槽帧同时增加播放计数并切换转速。技术证据确认触发与系统播放命令成功，硬件出声时延、本人主观手感/音色以实际体验为准。

源码71ac629及后续参考样式/端点修订1c7dba8均已按main队列合入并正常推送origin/main。71ac629的main实际提交178项逻辑通过；机械/音频纯模型此后未变。最终1c7dba8的main实际WPF构建无警告/错误、58项专项通过。独立单文件candidate-final八组验收96.67秒全部通过：native-tools、connection、message、approval（27）、control-api（27）、thinking-throttle（58）、typing、input，含逐帧运动、输入160帧与关闭清理。最终金属长柄/轴承/齿槽、横灯刻度、Light隐藏及窄Pro截图已目检。

同一已验证载荷Stage后经install-client-candidate.ps1更新正式路径C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe并启动，版本2.0.20+1c7dba8，PID21464；窗口可见、进程响应通过。程序和ClearDesk完整备份及替换前后数据摘要一致，安装46.63秒完成。新备份client-install-824747c9b84247dd82a9480ca6a16e35与前一份client-install-3a2001f7fe7b4aec8f0513c269ec88a5共同保留最近两份，旧的2.0.18安装备份按既有策略清理。

证据根win/artifacts/throttle-click-20261018：source-verification.json、main-ui/、candidate-final/validated.json及evidence/5bd091e369a041aa8dc2416b9abacaaa、local-install/local-install.json和backup-retention.json。最终SHA-256为D75813BE22B067A2611BEB7AE49ED0EAABD07B030D292CD8541CAE4C04C0F0E3。candidate/保留参考图追加前的旧基线验收，仅candidate-final被交付。自身工作区和缓存清理见cleanup.json；保留无关网关文档/其他任务记录。此次仅Windows客户端，无服务器变更。

## 2.0.19交付历史



2026-10-18，用户修订：仅保留前进一至四（low/medium/high/max），停止保持所选档位，图标停止旋转，拉杆左侧恢复发送箭头。2.0.19已正式安装并启动。

机械动作由先前连续阻尼跟随改为：短行程顶住卡点，越过阻力阈值后咬合下一档，短促落档和轻微回冲，松手锁在当前档。向相反方向有回差，卡点附近微动不反复切换；快速推过多个档位时，视觉逐个落槽。键盘上下/左右、Home/End及点击刻度仍可操作。旧P偏好读取为一档，新的选择只接受1–4；启动或停止任务均不修改偏好或拉杆位置。

`MechanicalThrottle`仅拥有机械行程和卡点状态，无WPF/文件/任务依赖；`ThinkingThrottle`将鼠标坐标转换成推杆行程，管理绘制和渲染订阅；`ThinkingPreferences`原子保存选择，失败不发布，控件回到保存值。MainWindow继续拥有任务、图标和发送按钮状态。沿用已上线网关的low/medium/high/max契约，无需修改或发布网关。

验证入口沿用`Aurora.AgentLoopChecks`及`--thinking-throttle-smoke`，正式候选使用`scripts/validate-permission-throttle-candidate.ps1`。旧P读取行为先出现预期失败，修正后172项逻辑检查通过，包括压住卡点、越阻切档、短促咬合/回冲、反向回差、快速连续档位、松手保持、卸载清理和旧偏好迁移；真实WPF18项通过，覆盖控件拖动入口、键盘、停止和完成后箭头/标志状态、Light/Pro及小窗口。新增`engagement-frames.json`及落档帧截图供检查运动过程。

直接调用链解耦复查：选择只由偏好发布；机械状态没有读取任务状态或保存数据；停止不进入机械位置重置；Render订阅在落槽完成、卸载时释放。此次边界复查通过。机械输入和渲染检查不等于本人实鼠主观手感验收。

源码d5a1a0e已按main队列合入并正常推送origin/main，main实际提交的172项检查通过。独立单文件候选八组验收97.95秒通过：native-tools、connection、message、approval、control-api、thinking-throttle、typing、input；拉杆18项，打字140项，另有输入160帧及关闭清理记录。落档逐帧记录展示先过冲、再小幅回冲，约121ms稳定落槽。截图已目检。

同一已验证候选经Stage交付并通过`install-client-candidate.ps1`更新到正式路径`C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，版本2.0.19+d5a1a0e，PID40508，进程响应、窗口可见通过。完整程序/用户数据备份及替换前后数据摘要一致；备份`client-install-3a2001f7fe7b4aec8f0513c269ec88a5`，与上一份2.0.18备份共同保留最近两份，安装40.15秒完成。未修改或发布服务器。

证据保存在主工作区`win/artifacts/throttle-detents-20261018/`：`candidate/validated.json`与其evidence目录、`local-install/local-install.json`及`backup-retention.json`。程序SHA-256为`268C5D4709B178EEE3592B9B2330450DC5B7EDAE1EB618A031802FE49A8EED41`；工作区/独立缓存清理回执为`cleanup.json`。原有不相关工作记录和网关运维文档修改保留。
