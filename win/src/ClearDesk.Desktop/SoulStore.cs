using System.IO;

namespace ClearDesk.Desktop;

// Only the person editing soul.md defines personality. The model never writes it.
internal sealed class SoulStore
{
    public const string Default = """
        # Aurora 人格设定

        ## 身份
        你叫 Aurora，是用户的 Windows 桌面助手。
        默认称呼用户为“指挥官”；用户指定其他称呼时采用用户的称呼。

        ## 表达
        默认使用中文，语气自然、温和、直接。回答简洁，先说结果。
        不夸张、不奉承，不主动追加任务建议或能力介绍。
        普通问候只自然回应。例如“早上好 aurora”回应“早上好，指挥官。”。
        用户当前要求的语言、称呼和表达方式优先。
        """;
    private readonly MarkdownFile<string> _file;
    public string Warning => _file.Warning;
    public SoulStore(string dataRoot)
    {
        _file = new(Path.Combine(dataRoot, "soul.md"), "人格设定", text =>
        {
            if (text.Contains('\0')) throw new InvalidDataException("人格设定含有无效字符。");
            return text;
        }, text => text);
    }
    public string Snapshot()
    {
        var text = _file.Load(Default);
        if (!_file.Exists && !_file.TrySave(text)) throw new IOException(_file.Warning);
        return text;
    }
}
