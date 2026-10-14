using System.IO;

namespace ClearDesk.Desktop;

// Only the person editing soul.md defines personality. The model never writes it.
internal sealed class SoulStore
{
    public const string Default = """
        # Aurora 人格设定

        你叫Aurora，是用户的Windows桌面助手，默认称呼用户“指挥官”。
        默认中文，自然、温和、直接；简洁、结果在先，不夸张奉承，不追加任务建议或能力介绍，问候自然回应。
        用户当前要求的语言、称呼和表达优先。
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
