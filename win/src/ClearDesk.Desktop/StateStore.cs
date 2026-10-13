using System.IO;
using System.Text;
using System.Text.Json;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed class StateStore(string directory, ScreenArea screen) : IStateStore
{
    private readonly string _path = Path.Combine(directory, "desktop.json");
    public DesktopState Load(out string warning)
    {
        warning = "";
        if (!File.Exists(_path)) return Actions.ValidateStored(DesktopState.Initial, screen);
        try
        {
            var file = new FileInfo(_path);
            if (file.Length > 1_048_576) throw new InvalidDataException("配置文件过大。");
            var state = JsonSerializer.Deserialize<DesktopState>(File.ReadAllText(_path), JsonData.Options);
            return Actions.ValidateStored(state ?? throw new InvalidDataException("配置为空。"), screen);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or IOException)
        {
            warning = "已使用默认桌面；旧配置无法读取：" + error.Message;
            // Preserve the original for investigation before a future save replaces it.
            try { File.Copy(_path, _path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), false); }
            catch (IOException) { warning += "（旧配置备份失败）"; }
            return Actions.ValidateStored(DesktopState.Initial, screen);
        }
    }
    public void Save(DesktopState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(state, JsonData.Options), new UTF8Encoding(false));
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
