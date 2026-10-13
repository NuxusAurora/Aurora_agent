using System.Globalization;
using System.Text.RegularExpressions;

namespace ClearDesk.Core;

public sealed record LyricLine(TimeSpan At, string Text);
public static partial class Lrc
{
    public static LyricLine[] Parse(string content)
    {
        if (content.Length > 1_048_576) throw new ArgumentException("歌词文件超过 1 MB。");
        var result = new List<LyricLine>();
        var offsetMatch = Offset().Match(content);
        var offset = offsetMatch.Success && int.TryParse(offsetMatch.Groups[1].Value, out var value) ? value : 0;
        foreach (var line in content.Split('\n'))
        {
            var tags = Timestamp().Matches(line);
            if (tags.Count == 0) continue;
            var text = Timestamp().Replace(line, "").Trim();
            foreach (Match tag in tags)
            {
                if (!double.TryParse(tag.Groups[2].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)) continue;
                var at = TimeSpan.FromSeconds(int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + seconds) - TimeSpan.FromMilliseconds(offset);
                result.Add(new(at, text));
            }
        }
        if (result.Count == 0) throw new ArgumentException("没有找到带时间标签的 LRC 歌词。");
        return result.OrderBy(x => x.At).ToArray();
    }
    public static string Current(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        var text = "";
        foreach (var line in lines) { if (line.At > position) break; text = line.Text; }
        return text;
    }
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]")] private static partial Regex Timestamp();
    [GeneratedRegex(@"\[offset:([+-]?\d+)\]", RegexOptions.IgnoreCase)] private static partial Regex Offset();
}
