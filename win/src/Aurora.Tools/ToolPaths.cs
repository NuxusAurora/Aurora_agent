namespace Aurora.Tools;

internal sealed class ToolPaths
{
    internal string Workspace { get; }
    private readonly string[] _protected;
    internal ToolPaths(string dataRoot, IEnumerable<string>? protectedRoots, string? workspaceRoot = null)
    {
        _protected = new[] { Path.GetFullPath(dataRoot), AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") }
            .Concat(protectedRoots ?? []).Where(path => !string.IsNullOrWhiteSpace(path)).Select(Path.GetFullPath).ToArray();
        Workspace = workspaceRoot is null ? Path.GetFullPath(Path.Combine(dataRoot, "agent-workspace")) :
            ProjectWorkspace(workspaceRoot, _protected);
        CheckLinks(Workspace); Directory.CreateDirectory(Workspace);
    }
    internal static string ProjectWorkspace(string path, IEnumerable<string> protectedRoots)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith("\\\\", StringComparison.Ordinal)) throw new ArgumentException("请选择本地完整项目目录。");
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (path.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path)!), StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("不能将整个磁盘作为自动批准的项目目录。");
        var sensitive = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            AppContext.BaseDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") }
            .Concat(protectedRoots).Where(root => !string.IsNullOrWhiteSpace(root)).Select(Path.GetFullPath);
        if (sensitive.Any(root => Inside(path, root) || Inside(root, path)))
            throw new UnauthorizedAccessException("项目目录不能覆盖Aurora配置、程序、系统或凭据目录。");
        CheckLinks(path); return path;
    }
    internal string Resolve(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("\\\\", StringComparison.Ordinal) || value.Contains(':') && !Path.IsPathFullyQualified(value))
            throw new ArgumentException("需要本地文件路径，相对路径使用Aurora工作区。");
        var path = Path.GetFullPath(value, Workspace);
        if (path.IndexOf(':', OperatingSystem.IsWindows() ? 2 : 0) >= 0 || path.StartsWith("\\\\", StringComparison.Ordinal))
            throw new ArgumentException("不接受设备路径、网络路径或备用数据流。");
        if (!Inside(path, Workspace) && _protected.Any(root => Inside(path, root)))
            throw new UnauthorizedAccessException("Aurora配置、程序及凭据目录不开放给文件工具。");
        CheckLinks(path);
        // A copied client may run outside the source checkout. Recognize the
        // sealed module at the target itself rather than relying only on cwd.
        for (var folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
            if (File.Exists(Path.Combine(folder, "Aurora.Recovery.csproj")) && File.Exists(Path.Combine(folder, "Frozen.targets")))
                throw new UnauthorizedAccessException("已封存的恢复内核不开放给Aurora文件工具。");
        return path;
    }
    internal bool IsWorkspace(string path) => Inside(path, Workspace);
    internal static bool Inside(string path, string root)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        root = Path.TrimEndingDirectorySeparator(root);
        return path.Equals(root, comparison) || path.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }
    internal static void CheckLinks(string path)
    {
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("文件工具不跟随符号链接或目录联接。");
    }
}
