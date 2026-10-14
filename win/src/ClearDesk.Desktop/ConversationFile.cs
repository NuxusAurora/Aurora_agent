using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClearDesk.Desktop;

// Versioned local snapshots. Neither the view nor the planner owns file mechanics.
internal sealed class ConversationFile<T>(string path, string label, long maximumBytes, Func<T, bool> valid)
{
    private sealed record Snapshot(int Version, T Data);
    private static readonly JsonSerializerOptions Options = new()
    { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true };
    private bool _canWrite = true;
    public string Warning { get; private set; } = "";

    public T Load(T empty)
    {
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return empty;
        try { return Read(path); }
        catch (Exception error) when (IsStorageError(error))
        {
            // Preserve malformed/current files before another save rotates the backup.
            if (File.Exists(path))
            {
                try { File.Copy(path, path + ".unreadable-" + Guid.NewGuid().ToString("N")); }
                catch (Exception preserve) when (IsStorageError(preserve)) { _canWrite = false; }
            }
            try
            {
                var restored = Read(path + ".bak");
                Warning = label + "已从上次备份恢复，最新文件无法读取。";
                return restored;
            }
            catch (Exception backup) when (IsStorageError(backup))
            {
                Warning = label + "无法恢复；原文件已保留，本次从空记录开始。";
                if (!_canWrite) Warning += "原文件未能备份，暂不覆盖。";
                return empty;
            }
        }
    }

    private T Read(string file)
    {
        if (new FileInfo(file).Length > maximumBytes) throw new InvalidDataException("记录过大。");
        using var input = File.OpenRead(file);
        var snapshot = JsonSerializer.Deserialize<Snapshot>(input, Options);
        if (snapshot is null || snapshot.Version != 1 || snapshot.Data is null || !valid(snapshot.Data))
            throw new InvalidDataException("记录格式无效。");
        return snapshot.Data;
    }

    public bool TrySave(T value)
    {
        if (!_canWrite) { Warning = label + "暂未保存：原文件无法备份，请检查本机数据目录权限。"; return false; }
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (!valid(value)) throw new InvalidDataException("记录格式无效。");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(file, new Snapshot(1, value), Options);
                if (file.Length > maximumBytes) throw new InvalidDataException("记录超过本机文件容量限制。");
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
            else File.Move(temporary, path);
            Warning = "";
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        { Warning = label + "暂未保存：" + error.Message; return false; }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception error) when (IsStorageError(error)) { }
        }
    }

    private static bool IsStorageError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException;
}
