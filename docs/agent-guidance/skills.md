# 按需技能索引

仅在触发时读取对应 SKILL.md；不因开新聊天扫描技能目录。路径使用前检查，失效时只在会话目录及实际用户技能目录定位同名版本。用户要求优先，技能不授予安装、发布或外部写入权限。

| 触发 | 技能文件 |
| --- | --- |
| 修改项目/共享产物前 | C:/Users/jacky/.codex/skills/project-workbook/SKILL.md |
| 功能、修复、重构、代码实施计划 | C:/Users/jacky/.codex/skills/decoupling-check/SKILL.md |
| 产品/交互/架构存在实质歧义 | C:/Users/jacky/.codex/skills/brainstorming/SKILL.md |
| 跨模块实施或复杂依赖计划 | C:/Users/jacky/.codex/skills/writing-plans/SKILL.md |
| 新增、修改或审查 UI | C:/Users/jacky/.codex/skills/ios-hig-design/SKILL.md 与 C:/Users/jacky/.agents/skills/avoid-ai-design/SKILL.md |
| 紧凑组件/悬浮面板（同时涉及整体 UI 时叠加上一行） | C:/Users/jacky/.codex/skills/widgetkit/SKILL.md |
| Codex/OpenAI 接入及产品问题 | C:/Users/jacky/.codex/skills/.system/openai-docs/SKILL.md |
| 缺陷、测试失败、意外行为 | C:/Users/jacky/.codex/skills/systematic-debugging/SKILL.md |
| 报告功能完成前 | C:/Users/jacky/.codex/skills/verification-before-completion/SKILL.md |
| 实质开发结束且需接续 | C:/Users/jacky/.codex/skills/maintaining-handoff-docs/SKILL.md |

UI 技能采用适用设计原则，尊重现有技术栈和用户指定风格。avoid-ai-design 纯审查用 detect 模式；实际视觉/动效未预览时明确标记待验证。ChatGPT Pets 不适用于 Aurora 的小猫。
