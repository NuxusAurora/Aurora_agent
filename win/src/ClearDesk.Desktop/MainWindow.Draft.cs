using System.IO;
namespace ClearDesk.Desktop;

public partial class MainWindow
{
    private ConversationFile<string>? _draft;
    internal void BindDraft(string applicationRoot)
    {
        _draft = new(Path.Combine(LightPaths.DataRoot(applicationRoot), "draft.json"), "草稿", long.MaxValue, value => value is not null);
        Request.Text = _draft.Load("");
        Closed += (_, _) => _draft.TrySave(Request.Text);
    }
}
