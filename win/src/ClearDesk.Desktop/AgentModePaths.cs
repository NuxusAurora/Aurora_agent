using System.IO;

namespace ClearDesk.Desktop;

// Account, desktop settings and legacy mixed history remain at the application root.
// No migration guesses the mode of an old message or copies it into both contexts.
public static class AgentModePaths
{
    public static string DataRoot(string applicationRoot, AgentVariant variant) =>
        Path.Combine(Path.GetFullPath(applicationRoot), variant switch
        {
            AgentVariant.Light => "light",
            AgentVariant.Pro => "pro",
            _ => throw new ArgumentOutOfRangeException(nameof(variant))
        });
}
