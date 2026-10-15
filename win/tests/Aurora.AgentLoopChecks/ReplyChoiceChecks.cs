using ClearDesk.Desktop;

internal static class ReplyChoiceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var choices = ReplyChoices.Parse("想采用哪种风格？\n1. 简约\n2. 深色\n3. 自己描述");
        check(choices?.Options.SequenceEqual(["简约", "深色", "自己描述"]) == true && choices.Question == "想采用哪种风格？", "clarification options preserve full answer labels");
        check(ReplyChoices.Parse("请选择位置：\r\n1、左侧\r\n2、右侧")?.Options.Length == 2, "Chinese list punctuation and CRLF produce choices");
        foreach (var text in new[] { "操作步骤：\n1. 打开设置\n2. 保存", "代码怎么写？\n```\n1. a\n2. b\n```", "你想怎么做？\n1. 甲", "你选哪个？\n1. 甲\n3. 乙", "你选哪个？\n1. 甲\n2. 甲", "你选哪个？\n1. 甲\n2. 乙\n说明：已经执行", "已完成。", "你选哪个？\n1. 甲\n2. 乙\n3. 丙\n4. 丁\n5. 戊" })
            check(ReplyChoices.Parse(text) is null, "non-choice or ambiguous output stays plain text: " + text.Split('\n')[0]);
    }
}
