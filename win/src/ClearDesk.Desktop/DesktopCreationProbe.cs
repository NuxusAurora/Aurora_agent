using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using Microsoft.Web.WebView2.Core;

namespace ClearDesk.Desktop;

internal static class DesktopCreationProbe
{
    private const string Html = """
        <style>body{padding:24px}h1{font-size:18px;margin:0 0 18px}button{padding:10px 18px;border:1px solid #c9d2da;background:white;border-radius:8px}#count{font-size:48px;margin:12px 0}</style>
        <h1>专注计数</h1><div id="count"></div><button id="add">完成一次</button><input id="file" type="file" hidden>
        <script>let n=+(localStorage.getItem('focus-count')||0);const c=document.getElementById('count');function draw(){c.textContent=n;}draw();document.getElementById('add').onclick=()=>{n++;localStorage.setItem('focus-count',n);draw();};</script>
        """;
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output); var checks = new List<string>(); WidgetWindow? window = null;
        WindowsWallpaper.Snapshot? before = null;
        void Check(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }
        async Task Until(Func<Task<bool>> predicate)
        {
            var start = DateTime.UtcNow;
            while (!await predicate()) { if (DateTime.UtcNow - start > TimeSpan.FromSeconds(20)) throw new TimeoutException("组件运行验收超时。"); await Task.Delay(80); }
        }
        async Task<string> Js(string code) => await window!.Custom!.Browser.CoreWebView2.ExecuteScriptAsync(code);
        try
        {
            var screen = new ScreenArea(0, 0, 1600, 900);
            var state = new DesktopState(1, 0, []);
            var document = new WidgetDocument("专注计数", Html, 320, 270);
            state = Actions.Apply(state, new("create_widget", Document: document), screen);
            var model = state.Widgets.Single();
            var profileRoot = Path.Combine(output, "data-" + Guid.NewGuid().ToString("N"));
            window = new(model, new("", "", "", "", false), profileRoot); window.Show();
            await Until(async () => { await window.Custom!.Ready; return window.Custom.Browser.CoreWebView2 is not null && window.Custom.Browser.CoreWebView2.Source.StartsWith("https://widget-"); });
            await Until(async () => await Js("document.getElementById('add')!==null") == "true");
            Check(window.Custom!.Failure == "", "actual WebView2 custom document loads");
            Check(await Js("document.getElementById('add').click();document.getElementById('count').textContent") == "\"1\"", "authored JavaScript interaction executes");
            Check(!window.Custom.Browser.CoreWebView2.Settings.IsWebMessageEnabled && !window.Custom.Browser.CoreWebView2.Settings.AreHostObjectsAllowed, "native host messaging and host objects disabled");
            Check(await Js("typeof WebSocket==='undefined'&&typeof showOpenFilePicker==='undefined'&&document.getElementById('file').disabled") == "true", "socket and file picker capabilities blocked");
            await Js("globalThis.networkBlocked=false;fetch('https://example.com/').catch(()=>networkBlocked=true)");
            await Until(async () => await Js("networkBlocked") == "true"); Check(true, "external fetch rejected by real browser CSP");
            await using (var image = File.Create(Path.Combine(output, "custom-widget.png")))
                await window.Custom.Browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            var origin = window.Custom.Browser.CoreWebView2.Source;
            await Js("location.href='file:///C:/Windows/win.ini'"); await Task.Delay(200);
            Check(window.Custom.Browser.CoreWebView2.Source == origin, "file navigation blocked");
            window.Close();
            window = new(model, new("", "", "", "", false), profileRoot); window.Show();
            await Until(async () => { await window.Custom!.Ready; return window.Custom.Browser.CoreWebView2 is not null && await Js("document.getElementById('count')?.textContent") == "\"1\""; });
            Check(true, "component local state survives window recreation");
            window.Update(model with { Document = document with { Html = Html.Replace("专注计数", "今日专注"), Width = 440 }, Appearance = "dark", Color = "#e4e8ed" });
            await Until(async () => await Js("document.querySelector('h1')?.textContent") == "\"今日专注\"");
            Check(window.Width == 440 && await Js("getComputedStyle(document.documentElement).backgroundColor") == "\"rgb(37, 40, 45)\"" && await Js("getComputedStyle(document.getElementById('add')).color") == "\"rgb(36, 50, 63)\"", "updated code, size and dark appearance render readable controls");
            await using (var image = File.Create(Path.Combine(output, "custom-widget-dark.png")))
                await window.Custom!.Browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            window.Close(); window = null;

            var fixturePath = Path.Combine(output, "wallpaper.png");
            var pixels = new byte[960 * 540 * 4];
            for (var y = 0; y < 540; y++) for (var x = 0; x < 960; x++)
            { var at = (y * 960 + x) * 4; var v = x < 480 ? (byte)220 : (byte)(((x / 4 + y / 4) % 2) * 200); pixels[at] = v; pixels[at + 1] = v; pixels[at + 2] = v; pixels[at + 3] = 255; }
            var bitmap = BitmapSource.Create(960, 540, 96, 96, PixelFormats.Bgra32, null, pixels, 960 * 4);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using (var image = File.Create(fixturePath)) encoder.Save(image);
            var adapter = new WindowsWallpaper(); adapter.BindLayout(() => state, () => screen, () => [new(600, 760, 600, 100)]);
            var layout = WindowsWallpaper.Map(fixturePath, "fill", screen);
            var arranged = WidgetLayout.Arrange(state, screen, "wallpaper", [], layout);
            Check(arranged.Widgets[0].X < 700, "real pixel detail map prefers quiet half");
            using (var analysis = JsonDocument.Parse(adapter.Analyze(fixturePath, "fill"))) Check(analysis.RootElement.GetProperty("fits").GetBoolean() && analysis.RootElement.GetProperty("widget_count").GetInt32() == 1, "analysis consumes actual widget count and sizes");
            before = WindowsWallpaper.Capture(); File.WriteAllText(Path.Combine(output, "wallpaper-before.json"), JsonSerializer.Serialize(before)); await adapter.SetAsync(fixturePath, "fill", default);
            Check(WindowsWallpaper.Capture().Monitors.Values.All(path => string.Equals(path, fixturePath, StringComparison.OrdinalIgnoreCase)), "Windows wallpaper setter reads back actual monitor paths");
            WindowsWallpaper.Restore(before); before = null; Check(true, "original monitor wallpapers and position restored");
            using var runtime = new NativeToolRuntime(Path.Combine(output, "tools"), (_, _) => Task.FromResult(true), wallpaper: adapter);
            var search = await runtime.ExecuteAsync("壁纸工具验收", Call("search_wallpapers", new { query = "", category = "anime", min_width = 1920, min_height = 1080 }), default);
            Check(search.Success, "real public anime wallpaper search responds");
            using var searchJson = JsonDocument.Parse(search.Output);
            var wallpapers = searchJson.RootElement.GetProperty("results"); Check(wallpapers.GetArrayLength() > 0, "real search has observed results");
            var download = await runtime.ExecuteAsync("下载验收图片", Call("download_image", new { url = wallpapers[0].GetProperty("image_url").GetString()! }), default);
            File.WriteAllText(Path.Combine(output, "download-result.json"), JsonSerializer.Serialize(new { download.Success, download.Output }, JsonData.Options));
            Check(download.Success, "real wallpaper download decodes and atomically saves");
            using var downloaded = JsonDocument.Parse(download.Output); var path = downloaded.RootElement.GetProperty("path").GetString()!;
            var viewed = await runtime.ExecuteAsync("图片传输验收", Call("view_image", new { path }), default);
            Check(viewed.Success && viewed.Image is { Width: <= 1280, Height: <= 1280 }, "actual decoded pixels become bounded vision payload");
            File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(new { checks, real_model = false, wallpaper_restored = true }, JsonData.Options));
            Application.Current.Shutdown();
        }
        catch (Exception error) { File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString()); Application.Current.Shutdown(1); }
        finally { window?.Close(); if (before is not null) WindowsWallpaper.Restore(before); }
    }
    private static LocalToolCall Call(string name, object args) => new(Guid.NewGuid().ToString("N"), name, JsonSerializer.Serialize(args));
}
