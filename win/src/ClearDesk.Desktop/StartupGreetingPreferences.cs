using System.IO;
using System.Text;

namespace ClearDesk.Desktop;

// Only records whether the welcome was presented. Name is supplied by presentation preferences.
public sealed class StartupGreetingPreferences
{
    private readonly string? _path;
    private bool _seen;
    public StartupGreetingPreferences(string? dataRoot = null)
    {
        _path = dataRoot is null ? null : Path.Combine(dataRoot, "startup-welcome.txt");
        _seen = _path is not null && File.Exists(_path);
    }

    public string Greeting(string? username)
    {
        var name = username?.Trim();
        if (string.IsNullOrEmpty(name)) return "欢迎，指挥官。";
        name = new string(name.Where(character => !char.IsControl(character)).Take(64).ToArray());
        return name.Length == 0 ? "欢迎，指挥官。" : $"欢迎，{name}。";
    }

    public void MarkPresented()
    {
        if (_seen) return;
        if (_path is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(Encoding.UTF8.GetBytes("1\n")); stream.Flush(true); }
                File.Move(temporary, _path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        _seen = true;
    }
}
