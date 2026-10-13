using System.IO;

namespace ClearDesk.Desktop;

public enum AgentVariant { Light, Pro }

// Owns only a product choice; provider credentials and layout state never enter this file.
public sealed class AgentVariantPreferences
{
    private readonly string? _path;
    public AgentVariant Current { get; private set; }

    public AgentVariantPreferences(string? dataRoot = null)
    {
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
            try
            {
                File.WriteAllText(temporary, variant == AgentVariant.Pro ? "pro" : "light");
                File.Move(temporary, _path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        // Commit the visible choice only after storage has succeeded.
        Current = variant;
    }
}
