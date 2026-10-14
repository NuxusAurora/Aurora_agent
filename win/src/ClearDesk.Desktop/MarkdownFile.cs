using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ClearDesk.Desktop;

// Owns file mechanics only. Callers own the document meaning and request snapshot.
internal sealed class MarkdownFile<T>(string path, string label, Func<string, T> parse, Func<T, string> format)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private string? _revision;
    private bool _canWrite = true;
    private bool _fromBackup;
    public string Warning { get; private set; } = "";
    public bool Exists => File.Exists(path) || File.Exists(path + ".bak");

    public T Load(T empty)
    {
        _canWrite = true; _fromBackup = false; Warning = ""; _revision = null;
        if (!Exists) return empty;
        try
        {
            var bytes = File.ReadAllBytes(path);
            _revision = Hash(bytes);
            return parse(Decode(bytes));
        }
        catch (Exception error) when (StorageError(error))
        {
            if (File.Exists(path))
            {
                try
                {
                    var bytes = File.ReadAllBytes(path); _revision = Hash(bytes);
                    // One preserved copy per content, even if several requests encounter it.
                    var preserved = path + ".unreadable-" + _revision;
                    if (!File.Exists(preserved)) File.WriteAllBytes(preserved, bytes);
                }
                catch (Exception preserve) when (StorageError(preserve)) { _canWrite = false; }
            }
            try
            {
                var recovered = parse(Decode(File.ReadAllBytes(path + ".bak")));
                _fromBackup = true;
                Warning = label + "已从上次备份恢复，最新文件无法读取。";
                return recovered;
            }
            catch (Exception backup) when (StorageError(backup))
            {
                _canWrite = false;
                Warning = label + "无法恢复；原文件未覆盖，请修复Markdown文件。";
                throw new IOException(Warning, error);
            }
        }
    }

    public bool TrySave(T value)
    {
        if (!_canWrite) { Warning = label + "暂未保存：原文件无法安全读取或保留。"; return false; }
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var text = format(value); _ = parse(text);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                file.Write(Utf8.GetBytes(text)); file.Flush(true);
            }
            var current = File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;
            if (current != _revision) throw new IOException("文件在本次请求期间已修改，请重试。");
            if (File.Exists(path)) File.Replace(temporary, path, _fromBackup ? null : path + ".bak", true);
            else File.Move(temporary, path);
            _revision = Hash(Utf8.GetBytes(text)); _fromBackup = false; Warning = "";
            return true;
        }
        catch (Exception error) when (StorageError(error))
        { Warning = label + "暂未保存：" + error.Message; return false; }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception error) when (StorageError(error)) { }
        }
    }

    private static string Decode(byte[] bytes) => Utf8.GetString(bytes).TrimStart('\uFEFF');
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool StorageError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException;
}
