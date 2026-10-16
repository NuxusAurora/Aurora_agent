using System.IO;

namespace ClearDesk.Desktop;

// Presentation state only; independent of account identity and the selected mode.
internal sealed class ModeIntroductionPreferences(string dataRoot)
{
    private readonly string _path = Path.Combine(dataRoot, "mode-introduction-v1.txt");
    public bool WasPresented => File.Exists(_path);

    public void MarkPresented()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, "1\n");
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
