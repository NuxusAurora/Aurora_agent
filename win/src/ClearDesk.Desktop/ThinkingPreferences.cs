using System.Globalization;
using System.IO;
using System.Threading;

namespace ClearDesk.Desktop;

// Owns the last deliberate choice. Parking the view never writes this preference.
public sealed class ThinkingPreferences
{
    private readonly string? _path;
    private int _gear = 3;
    public int Gear => Volatile.Read(ref _gear);
    public string Effort => EffortFor(Gear);
    public static string EffortFor(int gear) => gear switch
    { 0 => "none", 1 => "low", 2 => "medium", 3 => "high", 4 => "max", _ => throw new ArgumentOutOfRangeException(nameof(gear)) };
    public ThinkingPreferences(string? dataRoot = null)
    {
        if (dataRoot is null) return;
        _path = Path.Combine(dataRoot, "thinking-gear.txt");
        try { if (int.TryParse(File.ReadAllText(_path), out var gear) && gear is >= 0 and <= 4) _gear = gear; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
    public void Select(int gear)
    {
        _ = EffortFor(gear);
        if (gear == Gear) return;
        if (_path is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temporary, gear.ToString(CultureInfo.InvariantCulture)); File.Move(temporary, _path, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        Volatile.Write(ref _gear, gear);
    }
}
