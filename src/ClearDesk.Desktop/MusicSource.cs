using System.IO;
using System.Windows.Threading;
using Windows.Media.Control;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public sealed record MusicView(string Title, string Artist, string Line, string Hint, bool Playing, bool HasSong = false);

public interface IMusicViewSource
{
    MusicView Current { get; }
    event Action<MusicView>? Changed;
}

public sealed class MusicSource : IMusicViewSource, IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private LyricLine[] _lyrics = [];
    private string _boundSong = "";
    private string _filename = "";
    private bool _updating;
    private bool _disposed;
    public event Action<MusicView>? Changed;
    public MusicView Current { get; private set; } = new("网易云音乐", "", "等待歌词", "打开网易云播放音乐；导入 LRC 可显示歌词。", false);
    public MusicSource() => _timer.Tick += Tick;
    public void Start() => _timer.Start();
    private async void Tick(object? sender, EventArgs e)
    {
        if (_updating || _disposed) return;
        _updating = true;
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_disposed) return;
            _session = _manager.GetSessions().FirstOrDefault(x => x.SourceAppUserModelId.Contains("cloudmusic", StringComparison.OrdinalIgnoreCase) || x.SourceAppUserModelId.Contains("netease", StringComparison.OrdinalIgnoreCase));
            if (_session is null)
            {
                Publish(new("网易云音乐", "", _lyrics.Length > 0 ? _lyrics[0].Text : "等待歌词", _lyrics.Length > 0 ? "LRC 预览 · 等待网易云播放" : "未检测到网易云媒体会话；可先导入 LRC。", false));
                return;
            }
            var properties = await _session.TryGetMediaPropertiesAsync();
            if (_disposed) return;
            var song = properties.Title + "\0" + properties.Artist;
            if (_boundSong != "" && _boundSong != song) { _lyrics = []; _filename = ""; }
            _boundSong = song;
            var info = _session.GetPlaybackInfo();
            var hasSong = HasCurrentSong(properties.Title, info.PlaybackStatus);
            var timeline = _session.GetTimelineProperties();
            var playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var position = timeline.Position;
            if (playing) position += DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
            if (position < TimeSpan.Zero) position = TimeSpan.Zero;
            if (timeline.EndTime > TimeSpan.Zero && position > timeline.EndTime) position = timeline.EndTime;
            var line = _lyrics.Length > 0 ? Lrc.Current(_lyrics, position) : "等待歌词";
            Publish(new(properties.Title, properties.Artist, string.IsNullOrWhiteSpace(line) ? "♪" : line,
                _lyrics.Length > 0 ? $"{(playing ? "正在播放" : "已暂停")} · {_filename}" : "已连接歌曲信息；请导入对应 LRC 歌词。", playing, hasSong));
        }
        catch (Exception)
        { if (!_disposed) Publish(new("网易云音乐", "", "等待连接", "暂时无法读取系统媒体会话；可先导入 LRC。", false)); }
        finally { _updating = false; }
    }
    internal static bool HasCurrentSong(string? title, GlobalSystemMediaTransportControlsSessionPlaybackStatus status) =>
        !string.IsNullOrWhiteSpace(title) && status != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed;
    public void Import(string path)
    {
        if (new FileInfo(path).Length > 1_048_576) throw new ArgumentException("歌词文件超过 1 MB。");
        var lyrics = Lrc.Parse(File.ReadAllText(path));
        _lyrics = lyrics; _filename = Path.GetFileName(path);
        Publish(Current with { Line = lyrics[0].Text, Hint = "已导入 " + _filename + "；随网易云播放时间显示。" });
    }
    public async Task<string> ControlAsync(string operation, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var session = _session ?? throw new InvalidOperationException("没有检测到网易云媒体会话，请先在网易云中播放一首歌。");
        var result = operation switch
        {
            "play_pause" => await session.TryTogglePlayPauseAsync(),
            "next" => await session.TrySkipNextAsync(),
            "previous" => await session.TrySkipPreviousAsync(),
            _ => throw new ArgumentException("音乐操作无效。")
        };
        if (!result) throw new InvalidOperationException("网易云未接受这次播放操作。");
        return "网易云已接受" + (operation == "next" ? "下一首" : operation == "previous" ? "上一首" : "播放/暂停") + "操作。";
    }
    private void Publish(MusicView value) { if (_disposed || value == Current) return; Current = value; Changed?.Invoke(value); }
    public void Dispose() { _disposed = true; _timer.Stop(); _timer.Tick -= Tick; Changed = null; _session = null; _manager = null; }
}
