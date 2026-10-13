using System.Text.Json;
using ClearDesk.GatewayProtocol;

namespace Aurora.Tools;

// Request-local causal evidence. A pre-action image can never prove a later effect.
internal sealed class InteractionVerification
{
    private int _epoch;
    private readonly Dictionary<string, int> _pending = [];
    private readonly Dictionary<string, (string Path, int Epoch)> _captures = [];
    private readonly HashSet<string> _uploaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    public string Pending => string.Join("\n", _pending.Keys);
    public void Reset() { _epoch = 0; _pending.Clear(); _captures.Clear(); _uploaded.Clear(); _seen.Clear(); }
    public void Restore(string value) { foreach (var target in value.Split('\n', StringSplitOptions.RemoveEmptyEntries)) _pending[target] = ++_epoch; }
    public void Uploaded(string path) => _uploaded.Add(Path.GetFullPath(path));
    public void ModelTurnCompleted() { _seen.UnionWith(_uploaded); _uploaded.Clear(); }
    public void RequireSeen(string path)
    {
        if (!_seen.Contains(Path.GetFullPath(path))) throw new InvalidOperationException("先上传实际截图并等待模型收到图片，再操作此画面。");
    }
    public void RequirePostAction(string path)
    {
        RequireSeen(path);
        var captured = _captures.FirstOrDefault(pair => string.Equals(pair.Value.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        if (captured.Key is null || !_pending.TryGetValue(captured.Key, out var epoch) || captured.Value.Epoch <= epoch)
            throw new InvalidOperationException("验证必须使用本次操作之后重新取得并上传的画面。");
    }
    public void Record(string tool, string output)
    {
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        if (!root.TryGetProperty("verification_target", out var item) || item.ValueKind != JsonValueKind.String) return;
        var target = item.GetString()!;
        if (NativeToolCatalog.ChangesInteraction(tool)) _pending[target] = ++_epoch;
        if (root.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String)
            _captures[target] = (Path.GetFullPath(path.GetString()!), ++_epoch);
        if (tool is "browser_verify" or "verify_window" or "verify_visual" && root.TryGetProperty("verified", out var verified) && verified.ValueKind == JsonValueKind.True)
            _pending.Remove(target);
    }
}
