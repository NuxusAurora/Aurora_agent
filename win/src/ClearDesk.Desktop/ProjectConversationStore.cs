using System.IO;

namespace ClearDesk.Desktop;

public sealed record ProjectFolder(string Id, string Name, string Directory);
public sealed record ProjectChat(string Id, string ProjectId, string Title, bool TitleAssigned = false);
internal sealed record ProjectCatalog(ProjectFolder[] Projects, ProjectChat[] Chats, string? SelectedChat);

// Identity and selection only. Execution, credentials and UI do not live here.
public sealed class ProjectConversationStore
{
    private readonly string _root;
    private readonly ConversationFile<ProjectCatalog> _file;
    private ProjectCatalog _catalog;
    public IReadOnlyList<ProjectFolder> Projects => _catalog.Projects.ToArray();
    public IReadOnlyList<ProjectChat> Chats => _catalog.Chats.ToArray();
    public string? SelectedChat => _catalog.SelectedChat;
    public string Warning => _file.Warning;

    public ProjectConversationStore(string dataRoot)
    {
        _root = Path.GetFullPath(Path.Combine(dataRoot, "conversations"));
        _file = new(Path.Combine(dataRoot, "projects.json"), "项目与对话", long.MaxValue, Valid);
        _catalog = _file.Load(new([], [], null));
        // Existing IDs and paths stay intact; legacy aliases no longer label projects.
        _catalog = _catalog with { Projects = _catalog.Projects.Select(project => project with { Name = FolderName(project.Directory) }).ToArray() };
    }
    public static string FolderName(string directory) => Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
    public ProjectFolder AddProject(string directory)
    {
        var path = ValidateDirectory(directory);
        var existing = _catalog.Projects.FirstOrDefault(project => project.Directory.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        System.IO.Directory.CreateDirectory(path);
        var project = new ProjectFolder(Guid.NewGuid().ToString("N"), FolderName(path), path);
        Commit(_catalog with { Projects = [.. _catalog.Projects, project] });
        return project;
    }
    public ProjectChat AddChat(string projectId, string? discardId = null, bool select = true)
    {
        if (!_catalog.Projects.Any(project => project.Id == projectId)) throw new ArgumentException("项目不存在。");
        var chat = new ProjectChat(Guid.NewGuid().ToString("N"), projectId, "新对话");
        Commit(_catalog with { Chats = [.. _catalog.Chats.Where(chat => chat.Id != discardId), chat], SelectedChat = select ? chat.Id : _catalog.SelectedChat });
        return chat;
    }
    public void Select(string id, string? discardId = null)
    {
        if (!_catalog.Chats.Any(chat => chat.Id == id)) throw new ArgumentException("对话不存在。");
        if (discardId == id) throw new ArgumentException("不能清理目标对话。");
        if (_catalog.SelectedChat != id || discardId is not null) Commit(_catalog with { Chats = _catalog.Chats.Where(chat => chat.Id != discardId).ToArray(), SelectedChat = id });
    }
    internal void DiscardEmpty(IReadOnlySet<string> ids)
    {
        if (ids.Count == 0) return;
        var remaining = _catalog.Chats.Where(chat => !ids.Contains(chat.Id)).ToArray();
        Commit(_catalog with { Chats = remaining, SelectedChat = remaining.Any(chat => chat.Id == _catalog.SelectedChat) ? _catalog.SelectedChat : remaining.LastOrDefault()?.Id });
    }
    public void RenameChat(string id, string title)
    {
        title = title.Trim();
        if (title.Length is 0 or > 120 || title.Any(char.IsControl)) throw new ArgumentException("标题需要1–120个字符，不能换行。");
        if (!_catalog.Chats.Any(chat => chat.Id == id)) throw new ArgumentException("对话不存在。");
        Commit(_catalog with { Chats = _catalog.Chats.Select(chat => chat.Id == id ? chat with { Title = title, TitleAssigned = true } : chat).ToArray() });
    }
    public void RenameFromRequest(string id, string request)
    {
        var chat = _catalog.Chats.Single(value => value.Id == id);
        if (chat.TitleAssigned || chat.Title != "新对话" || string.IsNullOrWhiteSpace(request)) return;
        var title = request.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? "新对话";
        title = string.Concat(title.EnumerateRunes().Take(60).Select(rune => rune.ToString()));
        Commit(_catalog with { Chats = _catalog.Chats.Select(value => value.Id == id ? value with { Title = title, TitleAssigned = true } : value).ToArray() });
    }
    public string SessionDirectory(string id)
    {
        if (!_catalog.Chats.Any(chat => chat.Id == id)) throw new ArgumentException("对话不存在。");
        return Path.Combine(_root, id);
    }
    public static string ValidateDirectory(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.StartsWith("\\\\", StringComparison.Ordinal))
            throw new ArgumentException("请选择本地完整目录。");
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (path.Equals(Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path)!), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择项目目录，而不是整个磁盘。");
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || System.IO.Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new UnauthorizedAccessException("项目目录不能经过符号链接或目录联接。");
        return path;
    }
    private void Commit(ProjectCatalog next)
    {
        if (!_file.TrySave(next)) throw new IOException(_file.Warning);
        _catalog = next;
    }
    private static bool Valid(ProjectCatalog catalog)
    {
        if (catalog.Projects is null || catalog.Chats is null) return false;
        static bool Id(string? value) => Guid.TryParseExact(value, "N", out _);
        return catalog.Projects.All(project => project is not null && Id(project.Id) && !string.IsNullOrWhiteSpace(project.Name) &&
                Path.IsPathFullyQualified(project.Directory)) &&
            catalog.Projects.Select(project => project.Id).Distinct().Count() == catalog.Projects.Length &&
            catalog.Projects.Select(project => project.Directory).Distinct(StringComparer.OrdinalIgnoreCase).Count() == catalog.Projects.Length &&
            catalog.Chats.All(chat => chat is not null && Id(chat.Id) && !string.IsNullOrWhiteSpace(chat.Title) && catalog.Projects.Any(project => project.Id == chat.ProjectId)) &&
            catalog.Chats.Select(chat => chat.Id).Distinct().Count() == catalog.Chats.Length &&
            (catalog.SelectedChat is null || catalog.Chats.Any(chat => chat.Id == catalog.SelectedChat));
    }
}
