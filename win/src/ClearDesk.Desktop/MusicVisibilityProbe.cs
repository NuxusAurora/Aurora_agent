using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Windows.Media.Control;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

// Explicit acceptance mode only. It never starts a music client, calls AI or
// sends keyboard input. These song/lyric strings are test fixtures.
internal sealed class TestMusicViewSource : IMusicViewSource
{
    public MusicView Current { get; private set; } = new("", "", "", "", false);
    public event Action<MusicView>? Changed;
    public int Subscribers => Changed?.GetInvocationList().Length ?? 0;
    public void Set(MusicView value) { Current = value; Changed?.Invoke(value); }
}

internal static class MusicVisibilityProbe
{
    public static async Task RunAsync(string output, WidgetHost host, TestMusicViewSource music, ScreenArea screen)
    {
        Directory.CreateDirectory(output);
        try
        {
            void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
            async Task Render() => await Application.Current.Dispatcher.InvokeAsync(() =>
                { foreach (var window in host.Windows) window.UpdateLayout(); }, DispatcherPriority.Render);
            void Check(DesktopState layout)
            {
                Require(host.Windows.Select(x => x.Model).OrderBy(x => x.Id).SequenceEqual(layout.Widgets.OrderBy(x => x.Id)), "歌曲恢复后布局或外观发生变化。");
                foreach (var window in host.Windows) { NativeProbe.Verify(window); NativeProbe.VerifyPlacement(window); }
            }
            var empty = new MusicView("", "", "", "", false);
            var playing = new MusicView("验收歌曲", "测试源", "验收歌词", "仅测试", true, true);
            var layout = new DesktopState(1, 0, [
                new("lyrics-1", "lyrics", screen.X + 36, screen.Y + 80),
                new("lyrics-2", "lyrics", screen.X + 416, screen.Y + 80),
                new("cat-1", "cat", screen.X + 792, screen.Y + 80)]);
            Require(!MusicSource.HasCurrentSong(null, GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) &&
                !MusicSource.HasCurrentSong(" ", GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused) &&
                !MusicSource.HasCurrentSong("验收歌曲", GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed) &&
                MusicSource.HasCurrentSong("验收歌曲", GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused), "歌曲存在判断错误。");
            host.Apply(layout);
            Require(host.Windows.Count == 1 && host.Windows.Single().Model.Kind == "cat", "无曲启动仍出现歌词界面。");
            var cat = NativeProbe.Container(host.Windows.Single());
            music.Set(empty with { Line = "导入预览" });
            Require(host.Windows.Count == 1, "无歌曲的歌词更新不应打开卡片。");
            music.Set(playing);
            await Render(); Check(layout);
            var lyrics = host.Windows.Where(x => x.Model.Kind == "lyrics").Select(NativeProbe.Container).ToArray();
            music.Set(playing with { Playing = false });
            Require(host.Windows.Count == 3 && host.Windows.Where(x => x.Model.Kind == "lyrics").Select(NativeProbe.Container).SequenceEqual(lyrics), "暂停使歌词隐藏或重建。");
            music.Set(empty);
            Require(host.Windows.Count == 1 && lyrics.All(x => !NativeProbe.IsWindow(x)) && NativeProbe.Container(host.Windows.Single()) == cat, "无曲收起未释放歌词容器或影响小猫。");
            layout = layout with { Widgets = layout.Widgets.Select(x => x.Id == "lyrics-2" ? x with { X = x.X + 30, FontSize = 28, Color = "#335577" } : x).ToArray() };
            host.Apply(layout);
            Require(host.Windows.Count == 1, "无曲细调时显示了歌词。");
            var expected = layout.Copy();
            layout.Widgets[0] = layout.Widgets[0] with { FontSize = 36 };
            music.Set(playing);
            await Render(); Check(expected);
            music.Set(empty);
            host.Apply(expected with { Widgets = expected.Widgets.Where(x => x.Kind != "lyrics").ToArray() });
            music.Set(playing);
            Require(host.Windows.Count == 1, "恢复歌曲时重新创建了已删除的歌词。");
            host.Dispose();
            music.Set(playing);
            Require(music.Subscribers == 0 && host.Windows.Count == 0 && !NativeProbe.IsWindow(cat), "退出未清理订阅或容器。");
            File.WriteAllText(Path.Combine(output, "music-visibility.json"), JsonSerializer.Serialize(new {
                passed = true, simulated_music_source = true, no_song_hides_lyrics = true,
                song_restores_lyrics = true, pause_keeps_windows = true, containers_released = true,
                hidden_adjustments_restored = true, layout_copy_isolated = true, cat_unaffected = true,
                removed_lyrics_stay_removed = true, disposal_unsubscribes = true
            }, JsonData.Options));
            Application.Current.Shutdown(0);
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
    }
}
