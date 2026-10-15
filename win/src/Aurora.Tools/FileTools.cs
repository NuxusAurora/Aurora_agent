using System.Text;
using System.Text.Json;
using Aurora.Recovery;

namespace Aurora.Tools;

internal sealed class FileEditConflictException(string message) : IOException(message);
internal sealed class FileWriteConflictException(string message) : IOException(message);

internal static class FileTools
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int MaximumFile = 1_048_576;
    internal static async Task<string> ExecuteAsync(string tool, string path, JsonElement arguments, ToolPaths paths, CancellationToken cancellation, RecoveryJournal? recovery = null)
    {
        if (tool is "list_files" or "search_files") return await BrowseAsync(tool, path, arguments, paths, cancellation);
        if (tool == "write_file")
        {
            var overwrite = arguments.GetProperty("overwrite").GetBoolean();
            var existed = File.Exists(path);
            if (existed && !overwrite) throw new FileWriteConflictException("目标文件已存在且未修改；先读回内容，再决定编辑现有文件或使用新文件名。");
            var before = existed ? await ReadAsync(path, cancellation) : null;
            await CommitTrackedAsync(path, arguments.GetProperty("content").GetString()!, before, cancellation, recovery);
            return JsonSerializer.Serialize(new { path, written = true, characters = arguments.GetProperty("content").GetString()!.Length });
        }
        var text = await ReadAsync(path, cancellation);
        if (tool == "edit_file")
        {
            var old = arguments.GetProperty("old_text").GetString()!;
            if (old.Length == 0) throw new ArgumentException("替换原文不能为空。");
            var first = text.IndexOf(old, StringComparison.Ordinal);
            if (first < 0) throw new FileEditConflictException("未找到待替换原文，文件未修改；先读回同一文件再修正修改位置。");
            if (text.IndexOf(old, first + 1, StringComparison.Ordinal) >= 0) throw new FileEditConflictException("待替换原文匹配多处，文件未修改；先读回同一文件并补充唯一定位上下文。");
            var updated = text[..first] + arguments.GetProperty("new_text").GetString() + text[(first + old.Length)..];
            await CommitTrackedAsync(path, updated, text, cancellation, recovery);
            return JsonSerializer.Serialize(new { path, replacements = 1, verified = true });
        }
        var start = arguments.TryGetProperty("start_line", out var from) ? from.GetInt32() : 1;
        var limit = arguments.TryGetProperty("max_lines", out var max) ? max.GetInt32() : 200;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var selected = new List<object>(); var length = 0;
        for (var index = start - 1; index < lines.Length && selected.Count < limit; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            var line = lines[index][..Math.Min(lines[index].Length, 1000)];
            var item = new { line = index + 1, text = line, truncated = line.Length != lines[index].Length };
            if (length + JsonSerializer.Serialize(item).Length > 11000) break;
            selected.Add(item); length += JsonSerializer.Serialize(item).Length;
        }
        return JsonSerializer.Serialize(new { path, total_lines = lines.Length, lines = selected, truncated = start - 1 + selected.Count < lines.Length });
    }
    private static async Task CommitTrackedAsync(string path, string text, string? expected, CancellationToken cancellation, RecoveryJournal? recovery)
    {
        _ = recovery?.Begin(RecoveryJournal.FileTarget(path), "文件写入：" + Path.GetFileName(path), Utf8.GetBytes(text), true);
        await CommitAsync(path, text, expected, cancellation);
    }
    private static async Task<string> ReadAsync(string path, CancellationToken cancellation)
    {
        ToolPaths.CheckLinks(path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (input.Length > MaximumFile) throw new IOException("文本文件超过1MiB限制。");
        var bytes = new byte[input.Length]; await input.ReadExactlyAsync(bytes, cancellation);
        var offset = bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        var text = Utf8.GetString(bytes, offset, bytes.Length - offset);
        if (text.Contains('\0')) throw new IOException("文件不是可读取的UTF-8文本。");
        return text;
    }
    private static async Task CommitAsync(string path, string text, string? expected, CancellationToken cancellation)
    {
        if (Utf8.GetByteCount(text) > MaximumFile) throw new IOException("写入超过1MiB限制。");
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, ".aurora-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            { await output.WriteAsync(Utf8.GetBytes(text), cancellation); await output.FlushAsync(cancellation); output.Flush(true); }
            ToolPaths.CheckLinks(path);
            if (expected is not null && await ReadAsync(path, cancellation) != expected) throw new IOException("文件在操作期间被修改，原文件保留。");
            cancellation.ThrowIfCancellationRequested();
            if (expected is null) File.Move(temporary, path, false);
            else File.Replace(temporary, path, null);
            if (await ReadAsync(path, cancellation) != text) throw new IOException("写入后读回不一致，未报告成功。");
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static async Task<string> BrowseAsync(string tool, string path, JsonElement arguments, ToolPaths paths, CancellationToken cancellation)
    {
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("目录不存在。");
        var recursive = tool == "search_files" || arguments.TryGetProperty("recursive", out var recurse) && recurse.GetBoolean();
        var entries = new List<object>(); var directories = new Queue<(string Path, int Depth)>(); directories.Enqueue((path, 0));
        var visited = 0; var skipped = 0; var budget = 0; var truncated = false;
        var query = tool == "search_files" ? arguments.GetProperty("query").GetString()! : "";
        if (tool == "search_files" && query.Length == 0) throw new ArgumentException("搜索文本不能为空。");
        while (directories.Count > 0 && !truncated)
        {
            var current = directories.Dequeue(); ToolPaths.CheckLinks(current.Path);
            foreach (var entry in Directory.EnumerateFileSystemEntries(current.Path))
            {
                cancellation.ThrowIfCancellationRequested();
                if (++visited > 2000 || entries.Count >= 200 || budget > 10000) { truncated = true; break; }
                try { paths.Resolve(entry); } catch (UnauthorizedAccessException) { skipped++; continue; }
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                var directory = (attributes & FileAttributes.Directory) != 0;
                if (directory && recursive) { if (current.Depth < 5) directories.Enqueue((entry, current.Depth + 1)); else truncated = true; }
                if (tool == "list_files")
                { var item = new { path = entry, directory }; entries.Add(item); budget += JsonSerializer.Serialize(item).Length; }
                else if (!directory)
                {
                    string content;
                    try { content = await ReadAsync(entry, cancellation); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException) { skipped++; continue; }
                    var lines = content.Replace("\r\n", "\n").Split('\n');
                    for (var index = 0; index < lines.Length; index++)
                    {
                        if (!lines[index].Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                        var item = new { path = entry, line = index + 1, text = lines[index][..Math.Min(500, lines[index].Length)] };
                        entries.Add(item); budget += JsonSerializer.Serialize(item).Length;
                        if (entries.Count >= 200 || budget > 10000) { truncated = true; break; }
                    }
                }
            }
        }
        return JsonSerializer.Serialize(new { path, entries, skipped, truncated = truncated || directories.Count > 0 });
    }
}
