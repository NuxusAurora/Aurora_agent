using System.IO;
namespace ClearDesk.Desktop;

public static class LightPaths
{
    public static string DataRoot(string applicationRoot) => Path.Combine(applicationRoot, "light");
}
