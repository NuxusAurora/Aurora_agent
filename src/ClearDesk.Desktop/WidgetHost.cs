using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed class WidgetHost : IWidgetHost, IDisposable
{
    private readonly MusicSource _music;
    private readonly DesktopLayer _desktop;
    private readonly Dictionary<string, WidgetWindow> _windows = [];
    public IReadOnlyCollection<WidgetWindow> Windows => _windows.Values;
    public WidgetHost(MusicSource music, DesktopLayer desktop) { _music = music; _desktop = desktop; _music.Changed += OnMusicChanged; }
    public void Apply(DesktopState state)
    {
        foreach (var id in _windows.Keys.Except(state.Widgets.Select(x => x.Id)).ToArray())
        { var old = _windows[id]; old.Disconnect(); old.Close(); _windows.Remove(id); }
        foreach (var widget in state.Widgets)
        {
            if (!_windows.TryGetValue(widget.Id, out var window))
            {
                window = new WidgetWindow(widget, _music.Current);
                try { window.Show(); _desktop.Attach(window, widget.X, widget.Y, 4, 14); _windows.Add(widget.Id, window); }
                catch { window.Disconnect(); window.Close(); throw; }
            }
            else { window.Update(widget); _desktop.Place(window, widget.X, widget.Y); }
        }
    }
    private void OnMusicChanged(MusicView view) { foreach (var window in _windows.Values) window.UpdateMusic(view); }
    public void Dispose()
    {
        _music.Changed -= OnMusicChanged;
        foreach (var window in _windows.Values) { window.Disconnect(); window.Close(); }
        _windows.Clear();
    }
}
