using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;

internal static class WallpaperChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        var allow = true; var approvals = 0; using var source = new Images(); var adapter = new Adapter();
        using var runtime = new NativeToolRuntime(Path.Combine(root, "wallpapers"), (approval, _) => { approvals++; return Task.FromResult(allow); }, webHandler: source, wallpaper: adapter);
        async Task<LocalToolResult> Run(string name, object arguments) => await runtime.ExecuteAsync("壁纸与组件验收", new(Guid.NewGuid().ToString("N"), name, JsonSerializer.Serialize(arguments)), default);
        var search = await Run("search_wallpapers", new { query = "anime sky", category = "anime", min_width = 1920, min_height = 1080 });
        using (var result = JsonDocument.Parse(search.Output)) check(search.Success && result.RootElement.GetProperty("results").GetArrayLength() == 1 && source.Query!.Contains("categories=010") && source.Query.Contains("purity=100"), "anime search uses actual bounded SFW source parameters");
        allow = false; var before = source.Requests;
        check(!(await Run("search_wallpapers", new { query = "" })).Success && source.Requests == before, "network denial stops before source request");
        allow = true; source.Mode = "empty";
        using (var result = JsonDocument.Parse((await Run("search_wallpapers", new { query = "" })).Output)) check(result.RootElement.GetProperty("results").GetArrayLength() == 0, "empty wallpaper search is truthfully empty");
        source.Mode = "image";
        var download = await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" });
        using var image = JsonDocument.Parse(download.Output); var path = image.RootElement.GetProperty("path").GetString()!;
        check(download.Success && File.Exists(path) && File.Exists(path + ".source.json") && adapter.Inspections == 1, "download verifies decoding before publishing unique image and provenance");
        var other = await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" });
        using (var result = JsonDocument.Parse(other.Output)) check(result.RootElement.GetProperty("path").GetString() != path, "repeat downloads do not overwrite prior assets");
        allow = false; before = approvals;
        check(!(await Run("view_image", new { path })).Success && approvals == before + 1 && adapter.Previews == 0, "workspace image upload still requires explicit confirmation");
        check(!(await Run("set_wallpaper", new { path, position = "fill" })).Success && adapter.Sets == 0, "wallpaper denial never mutates OS adapter");
        allow = true;
        var viewed = await Run("view_image", new { path });
        check(viewed.Success && viewed.Image is not null && adapter.Previews == 1, "vision tool returns actual adapter pixels separate from text");
        before = approvals;
        check((await Run("analyze_wallpaper", new { path, position = "fill" })).Success && approvals == before, "workspace layout analysis reads local data without upload approval");
        check((await Run("set_wallpaper", new { path, position = "fit" })).Success && adapter.Sets == 1, "confirmed wallpaper mode reaches platform adapter");
        check(!(await Run("set_wallpaper", new { path, position = "invented" })).Success && adapter.Sets == 1, "invalid wallpaper mode rejects before adapter");
        var count = Directory.GetFiles(Path.GetDirectoryName(path)!).Length;
        source.Mode = "wrong-type"; check(!(await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" })).Success, "HTML cannot masquerade as downloaded image");
        source.Mode = "broken"; check(!(await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" })).Success && Directory.GetFiles(Path.GetDirectoryName(path)!).Length == count, "failed decode removes temporary file without replacing assets");
        source.Mode = "oversize"; check(!(await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" })).Success, "download rejects declared size above 20MiB");
        source.Mode = "redirect"; check(!(await Run("download_image", new { url = "https://w.wallhaven.cc/full/test.png" })).Success, "download refuses redirects rather than following changed destination");
        check(!Directory.EnumerateFiles(runtime.Workspace, "*.tmp", SearchOption.AllDirectories).Any(), "wallpaper tools clean their temporary artifacts");
        check(!(await Run("download_image", new { url = "http://127.0.0.1/image.png" })).Success, "image tool preserves public destination restriction");
        check(!(await Run("download_image", new { url = "https://u:p@example.com/image.png" })).Success, "image tool rejects embedded credentials");
        check(!source.SawCredential && !source.SawCookie, "wallpaper source receives no account credentials or cookies");
        using var legacy = new NativeToolRuntime(Path.Combine(root, "legacy"));
        check(!(await legacy.ExecuteAsync("test", new("legacy_image", "view_image", "{\"path\":\"a.png\"}"), default)).Success, "runtime without wallpaper adapter rejects new capability");
    }
    private sealed class Adapter : IWallpaperAdapter
    {
        public int Inspections, Previews, Sets;
        public ImageInformation Inspect(string path) { Inspections++; if (File.ReadAllBytes(path)[0] != 137) throw new InvalidDataException("broken image"); return new(1920, 1080, "png"); }
        public ToolImage Preview(string path) { Previews++; return new("image/jpeg", Convert.ToBase64String([255, 216, 255, 217]), 1, 1); }
        public string Analyze(string path, string position) => "{\"fits\":true}";
        public Task<string> SetAsync(string path, string position, CancellationToken cancellation) { Sets++; return Task.FromResult("verified " + position); }
    }
    private sealed class Images : HttpMessageHandler
    {
        public string Mode = "search"; public int Requests; public string? Query; public bool SawCredential, SawCookie;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Requests++; Query = request.RequestUri!.Query; SawCredential |= request.Headers.Authorization is not null; SawCookie |= request.Headers.Contains("Cookie");
            if (Mode is "search" or "empty") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { data = Mode == "empty" ? Array.Empty<object>() : new object[] {
                new { id = "observed", purity = "sfw", path = "https://w.wallhaven.cc/full/test.png", url = "https://wallhaven.cc/w/observed", thumbs = new { large = "https://th.wallhaven.cc/lg/ab/observed.jpg" }, dimension_x = 1920, dimension_y = 1080, category = "anime", colors = new[] { "#eeeeee" } } } }) });
            HttpContent content = Mode == "wrong-type" ? new StringContent("<html>not pixels</html>") : new ByteArrayContent(Mode == "broken" ? new byte[] { 0 } : new byte[] { 137, 80, 78, 71 });
            if (Mode != "wrong-type") content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            if (Mode == "oversize") content.Headers.ContentLength = 21 * 1024 * 1024;
            return Task.FromResult(new HttpResponseMessage(Mode == "redirect" ? HttpStatusCode.Redirect : HttpStatusCode.OK) { Content = content });
        }
    }
}
