using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed class WidgetHost : IWidgetHost, IDisposable
{
    private readonly IMusicViewSource _music;
    private readonly DesktopLayer _desktop;
    private readonly string? _dataRoot;
    private readonly Dictionary<string, WidgetWindow> _windows = [];
    private DesktopState? _layout;
    private bool _hadSong;
    public IReadOnlyCollection<WidgetWindow> Windows => _windows.Values;
    public WidgetHost(IMusicViewSource music, DesktopLayer desktop, string? dataRoot = null) { _music = music; _desktop = desktop; _dataRoot = dataRoot; _music.Changed += OnMusicChanged; }
    public void Apply(DesktopState state)
    {
        _layout = state.Copy();
        Reconcile(_layout, _music.Current);
    }
    private void Reconcile(DesktopState state, MusicView music)
    {
        var visible = state.Widgets.Where(x => x.Kind != "lyrics" || music.HasSong).ToArray();
        foreach (var id in _windows.Keys.Except(visible.Select(x => x.Id)).ToArray())
        { var old = _windows[id]; old.Disconnect(); old.Close(); _windows.Remove(id); }
        foreach (var widget in visible)
        {
            if (!_windows.TryGetValue(widget.Id, out var window))
            {
                window = new WidgetWindow(widget, music, _dataRoot);
                try { window.Show(); _desktop.Attach(window, widget.X, widget.Y, 4, 14); _windows.Add(widget.Id, window); }
                catch { window.Disconnect(); window.Close(); throw; }
            }
            else { window.Update(widget); _desktop.Place(window, widget.X, widget.Y); }
        }
        _hadSong = music.HasSong;
    }
    private void OnMusicChanged(MusicView view)
    {
        if (_layout is not null && view.HasSong != _hadSong) Reconcile(_layout, view);
        foreach (var window in _windows.Values) window.UpdateMusic(view);
    }
    public void Dispose()
    {
        _music.Changed -= OnMusicChanged;
        foreach (var window in _windows.Values) { window.Disconnect(); window.Close(); }
        _windows.Clear();
        _layout = null;
    }
}
