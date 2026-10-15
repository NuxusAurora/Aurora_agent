using System.Text.RegularExpressions;

namespace ClearDesk.Desktop;

// A presentation hint only. Selecting a reply never grants tool approval.
internal sealed record ReplyChoices(string Question, string[] Options)
{
    internal static ReplyChoices? Parse(string text)
    {
        if (text.Length > 1600 || text.Contains("```", StringComparison.Ordinal)) return null;
        var lines = text.Replace("\r", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var first = Array.FindIndex(lines, line => Item.IsMatch(line));
        if (first <= 0 || lines.Length - first is < 2 or > 4) return null;
        var question = string.Join("\n", lines[..first]);
        if (question.Length > 240 || !(question.EndsWith('?') || question.EndsWith('？') || question.Contains("请选择", StringComparison.Ordinal))) return null;
        var options = new List<string>();
        for (var index = first; index < lines.Length; index++)
        {
            var match = Item.Match(lines[index]);
            if (!match.Success || match.Groups[1].Value != (options.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) return null;
            var option = match.Groups[2].Value.Trim();
            if (option.Length is < 1 or > 120 || options.Contains(option, StringComparer.Ordinal)) return null;
            options.Add(option);
        }
        return new(question, [.. options]);
    }

    private static readonly Regex Item = new(@"^([1-4])[.、)）]\s*(\S.*)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}
