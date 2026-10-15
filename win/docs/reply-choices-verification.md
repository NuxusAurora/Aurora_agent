# 回答选项与自由输入（2026-10-15）

## 行为与入口

Windows Light/Pro需要用户决定、有合适候选时，GatewayPlanner在现有上下文中提供呈现偏好：一个短问题与2–4个编号回答。ReplyChoices仅解析这种文字，不改网关JSON契约，不需要部署网关。模型未按此格式输出时仍完整显示原文，不把普通答复强行转换成选项。

MainWindow.ReplyChoices在输入框上方显示回答按钮，输入框始终可编辑。点击通过RunRequestAsync提交选项全文；已输入的补充文字与选项一并提交。自由输入直接发送即可，不要求选择现有答案。当前会话发送后/忙碌时隐藏选项，项目切换、Light/Pro切换及重启均按各自最后一条消息派生；其他会话的按钮或已脱离视图的旧按钮不得提交。

这是对话回答，不是工具批准；原生审批和一键批准策略保持原有入口。无新持久化数据、外部依赖、计时器或工具执行器。选择结果只作为普通用户消息记录。

## 验证

`rtk proxy dotnet run --project win/tests/Aurora.AgentLoopChecks -- <独立目录>`：131项通过，包括问题候选、中文编号和CRLF、代码/普通步骤/缺号/重复/多余尾文拒绝及原会话隔离回归。

开发构建零警告/零错误；`Aurora.exe --input-smoke <独立目录>`通过选项显示、自由输入、无裁切/遮挡、点击提交与回答后收起；`--project-smoke`通过Pro选项、跨会话不泄漏、返回恢复与Light/Pro隔离，含既有项目对话回归。Light最终展开截图已目检，沿用既有深色、字体、按钮聚焦/悬停风格。

旧input-smoke入口误用正式单实例互斥锁，现与其他隔离UI探针共用独立数据和按输出目录区分的探针锁；最终分派排除重复启动MessageExpandProbe。输入探针等待ApplicationIdle，保证Loaded优先级的真实视图刷新完成。请求收尾在释放忙碌状态后刷新选项。

正式候选专项验证：`scripts/deliver-candidate.ps1 -Action Validate -CandidateDirectory <目录> -ValidationScript scripts/validate-reply-choices-candidate.ps1`，串行运行native-tools/connection/message/input/project五类隔离验收，再Stage与正式安装；不使用测试数据替代用户数据。

## 解耦与交付

解耦复查通过，限GatewayPlanner呈现偏好→普通reply、独立ReplyChoices解析→MainWindow当前会话展示→既有发送链。解析无WPF/领域依赖，UI不直接执行工具或修改Session内部状态，无新反向引用或共享可变领域状态；退出沿用既有视图/动画清理。

源码`20af3f8`已在main；main上131项逻辑检查及正式自包含EXE的native-tools/connection/message/input/project五组验收全部通过，其中项目WPF为52项。候选`artifacts/reply-choices/candidate-20af3f8`的`validated.json`绑定本次EXE摘要与完整证据目录；最终Light/Pro截图均已目检。生成证据不纳入源码提交。

同一EXE已通过Stage安装至`C:/Users/jacky/AppData/Local/Programs/Aurora/Aurora.exe`，版本`2.0.2+20af3f8`。SHA-256为`88CDD8015AE51E7D35FE4E80F96BDE1A88168573F5ECFD33F93526B348FC85E8`；正常退出、受限ACL完整程序/数据备份、替换前后数据摘要一致、正式路径启动窗口可见/响应正常均通过。回执在`artifacts/reply-choices/local-install-20af3f8/local-install.json`，受保护备份保留；未发布服务器。
