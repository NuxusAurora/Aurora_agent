using System.IO;

namespace ClearDesk.Desktop;

internal sealed class WindowPinPreferences
{
    private readonly string _path;
    internal bool IsPinned { get; private set; }
    internal WindowPinPreferences(string dataRoot)
    {
        _path = Path.Combine(dataRoot, "window-topmost.txt");
        try { IsPinned = File.Exists(_path) && bool.TryParse(File.ReadAllText(_path), out var pinned) && pinned; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
    internal void Save(bool pinned)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, pinned ? "true" : "false");
            File.Move(temporary, _path, true);
            IsPinned = pinned;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
