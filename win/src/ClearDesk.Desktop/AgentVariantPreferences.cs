using System.IO;

namespace ClearDesk.Desktop;

public enum AgentVariant { Light, Pro }

// Owns only a product choice; provider credentials and layout state never enter this file.
public sealed class AgentVariantPreferences
{
    private readonly string? _path;
    private readonly Aurora.Recovery.RecoveryJournal? _recovery;
    public AgentVariant Current { get; private set; }

    public AgentVariantPreferences(string? dataRoot = null, Aurora.Recovery.RecoveryJournal? recovery = null)
    {
        _recovery = recovery;
        if (dataRoot is null) return;
        _path = Path.Combine(dataRoot, "agent-variant.txt");
        try { Current = File.Exists(_path) && File.ReadAllText(_path).Trim() == "pro" ? AgentVariant.Pro : AgentVariant.Light; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Current = AgentVariant.Light; }
    }

    public void Select(AgentVariant variant)
    {
        if (!Enum.IsDefined(variant)) throw new ArgumentOutOfRangeException(nameof(variant));
        if (variant == Current) return;
        if (_path is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var text = variant == AgentVariant.Pro ? "pro" : "light";
            _ = _recovery?.Begin(Aurora.Recovery.RecoveryJournal.FileTarget(_path), "Aurora模式选择", System.Text.Encoding.UTF8.GetBytes(text), true);
            try
            {
                File.WriteAllText(temporary, text);
                File.Move(temporary, _path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        // Commit the visible choice only after storage has succeeded.
        Current = variant;
    }
}
