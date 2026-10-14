using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class MemoryMarkdown
{
    public static bool Valid(UserMemoryEntry[] entries) => entries.All(entry => entry is not null &&
        Guid.TryParseExact(entry.Id, "N", out _) && entry.Kind is "instruction" or "preference" &&
        UserMemory.IsSafeText(entry.Text)) && entries.Select(entry => entry.Id).Distinct().Count() == entries.Length;

    public static string Format(UserMemoryEntry[] entries)
    {
        if (!Valid(entries)) throw new InvalidDataException("记忆条目无效。");
        var result = new StringBuilder("# Aurora 长期记忆\n");
        foreach (var entry in entries)
        {
            result.Append("\n## ").Append(entry.Kind == "instruction" ? "指令" : "喜好").Append(" · ").Append(entry.Id)
                .Append("\n<!-- updated-at: ").Append(entry.UpdatedAt.ToString("O", CultureInfo.InvariantCulture)).Append(" -->\n\n")
                .Append(string.Join("\n", entry.Text.Split('\n').Select(line => "> " + line))).Append('\n');
        }
        return result.ToString();
    }

    public static UserMemoryEntry[] Parse(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return [];
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        if (lines[0].Trim() != "# Aurora 长期记忆") throw new InvalidDataException("记忆文件标题无效。");
        var entries = new List<UserMemoryEntry>(); var text = new StringBuilder();
        string? kind = null, id = null; var updated = DateTimeOffset.UnixEpoch;
        void Finish()
        {
            if (kind is null)
            { if (text.ToString().Trim().Length != 0) throw new InvalidDataException("记忆内容需要指令或喜好标题。"); return; }
            var body = text.ToString().Trim('\n');
            var bodyLines = body.Split('\n');
            var quotation = bodyLines.All(line => line.StartsWith("> ", StringComparison.Ordinal))
                ? string.Join("\n", bodyLines.Select(line => line[2..])) : body.Trim();
            if (!UserMemory.IsSafeText(quotation)) throw new InvalidDataException("记忆不能包含空条目、代码或凭据。");
            var identity = id ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kind + "\0" + quotation)))[..32].ToLowerInvariant();
            entries.Add(new(identity, kind, quotation, updated));
        }
        foreach (var line in lines.Skip(1))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Finish(); text.Clear(); updated = DateTimeOffset.UnixEpoch;
                var heading = Regex.Match(line, @"^## (指令|喜好)(?: · ([a-fA-F0-9]{32}))?\s*$");
                if (!heading.Success) throw new InvalidDataException("记忆标题需为指令或喜好及可选Id。");
                kind = heading.Groups[1].Value == "指令" ? "instruction" : "preference";
                id = heading.Groups[2].Success ? heading.Groups[2].Value.ToLowerInvariant() : null;
            }
            else if (line.StartsWith("<!-- updated-at:", StringComparison.Ordinal) && kind is not null && text.ToString().Trim().Length == 0)
            {
                var match = Regex.Match(line, @"^<!-- updated-at: (.+) -->$");
                if (!match.Success || !DateTimeOffset.TryParseExact(match.Groups[1].Value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out updated))
                    throw new InvalidDataException("记忆更新时间无效。");
            }
            else text.Append(line).Append('\n');
        }
        Finish();
        var result = entries.ToArray();
        if (!Valid(result)) throw new InvalidDataException("记忆Id重复或条目无效。");
        return result;
    }
}
