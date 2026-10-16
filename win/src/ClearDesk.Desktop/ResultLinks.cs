using System.IO;
using System.Text.RegularExpressions;

namespace ClearDesk.Desktop;

// Recognition is inert: opening and downloading require an explicit UI action.
internal sealed record ResultLink(string Address, bool IsFile)
{
    internal static ResultLink? Parse(string value)
    {
        value = value.Trim().Trim('<', '>').Replace("\\(", "(").Replace("\\)", ")");
        if (Regex.IsMatch(value, @"^[A-Za-z]:[\\/]"))
        {
            try { return new(Path.GetFullPath(value), true); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0) return new(uri.AbsoluteUri, false);
        if (uri.IsFile && !uri.IsUnc && Regex.IsMatch(uri.LocalPath, @"^[A-Za-z]:[\\/]")) return Parse(uri.LocalPath);
        return null;
    }
}

internal sealed record ResultTextPart(string Text, ResultLink? Link = null);

internal static class ResultLinks
{
    // Markdown destinations allow spaces in <...> and balanced parentheses in file names/URLs.
    private static readonly Regex Tokens = new(
        "```[\\s\\S]*?(?:```|$)|(?<!!)(?:\\[(?<label>[^\\]\\r\\n]+)\\]\\((?<target><[^>\\r\\n]+>|(?:[^()\\r\\n]|\\([^()\\r\\n]*\\))+)\\))|`(?<code>[^`\\r\\n]+)`|(?<bare>https?://[^\\s<>`\"，。；！？]+|[A-Za-z]:[\\\\/][^\\s<>`\"，。；！？]+)",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    internal static IReadOnlyList<ResultTextPart> Read(string text)
    {
        var parts = new List<ResultTextPart>(); var offset = 0;
        try
        {
            foreach (Match match in Tokens.Matches(text))
            {
                if (match.Index > offset) parts.Add(new(text[offset..match.Index]));
                var value = match.Groups["target"].Success ? match.Groups["target"].Value :
                    match.Groups["code"].Success ? match.Groups["code"].Value : match.Groups["bare"].Value;
                var suffix = "";
                if (match.Groups["bare"].Success)
                {
                    var trimmed = value.TrimEnd('.', ',', ';', '!', '?', '，', '。', '；', '！', '？');
                    while (trimmed.EndsWith(')') && trimmed.Count(c => c == ')') > trimmed.Count(c => c == '(')) trimmed = trimmed[..^1];
                    suffix = value[trimmed.Length..]; value = trimmed;
                }
                var link = ResultLink.Parse(value);
                parts.Add(link is null ? new(match.Value) : new(match.Groups["label"].Success ? match.Groups["label"].Value : value, link));
                if (link is not null && suffix.Length > 0) parts.Add(new(suffix));
                offset = match.Index + match.Length;
            }
        }
        catch (RegexMatchTimeoutException) { return [new(text)]; }
        if (offset < text.Length) parts.Add(new(text[offset..]));
        return parts;
    }
}
