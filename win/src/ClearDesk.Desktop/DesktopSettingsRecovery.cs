using System.IO;
using System.Text.Json;
using Aurora.Recovery;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// These files share dock identities and template/widget contracts. Capture them
// together so a conflict cannot remove an entry still referenced by a retained look.
internal sealed class DesktopSettingsRecovery(string dataRoot, RecoveryJournal journal) : IRecoveryTarget
{
    internal const string Target = "settings:desktop";
    private static readonly string[] Names = ["desktop.json", "look.json", "dock-entries.json"];
    private Dictionary<string, byte[]?> Snapshot()
    {
        var files = new Dictionary<string, byte[]?>();
        foreach (var name in Names)
        {
            var path = Path.Combine(dataRoot, name); RecoveryJournal.CheckLinks(path);
            if (Directory.Exists(path)) throw new IOException("桌面配置目标变成了目录：" + name);
            if (File.Exists(path) && new FileInfo(path).Length > 1_048_576) throw new IOException("桌面配置过大：" + name);
            files.Add(name, File.Exists(path) ? File.ReadAllBytes(path) : null);
        }
        return files;
    }
    public byte[]? Read(string target) => JsonSerializer.SerializeToUtf8Bytes(Snapshot(), JsonData.Options);
    internal void RecordWidgetStorage() => journal.RecordIrreversible("自编组件浏览器存储：组件配置可恢复，交互产生的localStorage及WebView2缓存不回退");
    internal string Begin(string path, string label, byte[] bytes)
    {
        var expected = Snapshot(); var name = Path.GetFileName(path);
        if (!Names.Contains(name) || !Path.GetFullPath(path).Equals(Path.GetFullPath(Path.Combine(dataRoot, name)), StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("不支持的桌面配置路径。");
        expected[name] = bytes;
        return journal.Begin(Target, label, JsonSerializer.SerializeToUtf8Bytes(expected, JsonData.Options), true);
    }
    internal void Change(string path, string label, byte[] bytes, Action write)
    { _ = Begin(path,label,bytes); write(); }
    public void Restore(string target, byte[]? snapshot)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, byte[]?>>(snapshot!,JsonData.Options) ?? throw new InvalidDataException("桌面配置恢复快照为空。");
        if (values.Count != Names.Length || Names.Any(name=>!values.ContainsKey(name))) throw new InvalidDataException("桌面配置恢复快照无效。");
        var before = Snapshot(); var written = new List<string>();
        try
        {
            foreach (var name in Names) { if (Equal(before[name],values[name])) continue; Write(name, values[name]);written.Add(name); }
            var observed=Snapshot();if(Names.Any(name=>!Equal(values[name],observed[name])))throw new IOException("桌面配置恢复后读回不一致。");
        }
        catch(Exception error)
        {
            try { foreach(var name in written.AsEnumerable().Reverse()) Write(name,before[name]); }
            catch(Exception rollback){throw new IOException("桌面配置恢复失败，补偿也未完成；原始快照保留。",new AggregateException(error,rollback));}
            throw;
        }
    }
    private static bool Equal(byte[]? a,byte[]? b)=>a is null?b is null:b is not null&&a.AsSpan().SequenceEqual(b);
    private void Write(string name,byte[]? bytes)
    {
        var path=Path.Combine(dataRoot,name);RecoveryJournal.CheckLinks(path);
        if(bytes is null){File.Delete(path);return;}
        var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){output.Write(bytes);output.Flush(true);}
            RecoveryJournal.CheckLinks(path);if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path,false);
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
