using System.Text.Json;
using ClearDesk.GatewayProtocol;
using Aurora.Recovery;

namespace Aurora.Tools;

public sealed class NativeToolRuntime : INativeLocalToolRuntime, IDisposable
{
    private readonly ToolPaths _paths;
    private readonly Func<ToolApproval, CancellationToken, Task<bool>>? _approve;
    private readonly IDesktopToolAdapter? _desktop;
    private readonly IWallpaperAdapter? _wallpaper;
    private readonly RecoveryJournal? _recovery;
    private readonly HttpClient _http;
    private readonly HttpClient _wallhavenHttp;
    private readonly CancellationTokenSource _closing = new();
    private readonly SemaphoreSlim _execution = new(1);
    private readonly SemaphoreSlim _requests = new(1);
    private bool _disposed;
    public string Workspace => _paths.Workspace;
    public bool DesktopCreationAvailable => _wallpaper is not null;
    public static void ValidateArtifactPath(string workspace, string path)
    {
        if (!ToolPaths.Inside(Path.GetFullPath(path), Path.GetFullPath(workspace))) throw new UnauthorizedAccessException("工具产物必须保存在Aurora工作区。");
        ToolPaths.CheckLinks(path);
    }
    public async Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _closing.Token);
        await _requests.WaitAsync(lifetime.Token);
        try { _desktop?.Reset(); return new RequestScope(this); }
        catch { _requests.Release(); throw; }
    }
    private sealed class RequestScope(NativeToolRuntime owner) : IAsyncDisposable
    {
        private bool _closed;
        public ValueTask DisposeAsync()
        {
            if (!_closed) { _closed = true; try { owner._desktop?.Reset(); } finally { owner._requests.Release(); } }
            return ValueTask.CompletedTask;
        }
    }
    public NativeToolRuntime(string dataRoot, Func<ToolApproval, CancellationToken, Task<bool>>? approve = null,
        IDesktopToolAdapter? desktop = null, IEnumerable<string>? protectedRoots = null, HttpMessageHandler? webHandler = null, IWallpaperAdapter? wallpaper = null, RecoveryJournal? recovery = null)
    {
        _paths = new(dataRoot, protectedRoots); _approve = approve; _desktop = desktop; _wallpaper = wallpaper; _recovery = recovery;
        _http = new(webHandler ?? WebTool.CreateHandler())
            { Timeout = TimeSpan.FromSeconds(20) };
        // Only the fixed trusted wallpaper service uses the user's system proxy.
        // Arbitrary fetch/download targets retain the existing direct, DNS-pinned transport.
        _wallhavenHttp = webHandler is not null ? _http : new HttpClient(new SocketsHttpHandler
            { AllowAutoRedirect = false, UseCookies = false, UseProxy = true, Credentials = null, DefaultProxyCredentials = null })
            { Timeout = TimeSpan.FromSeconds(30) };
    }
    public async Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _closing.Token);
        var token = lifetime.Token;
        await _execution.WaitAsync(token);
        try
        {
            LocalTools.ValidateCalls([call]); NativeToolCatalog.ValidateMode([call], true, DesktopCreationAvailable);
            if (string.IsNullOrWhiteSpace(userRequest)) throw new ArgumentException("工具缺少原始用户请求。");
            var arguments = NativeToolCatalog.Arguments(call);
            var path = arguments.TryGetProperty("path", out var value) ? _paths.Resolve(value.GetString()!) : null;
            if (call.Name == "run_shell") path = _paths.Resolve(arguments.GetProperty("working_directory").GetString()!);
            // Confirm the exact operation; the model cannot approve its own call.
            var needsApproval = path is null || !_paths.IsWorkspace(path) || call.Name is "run_shell" or "set_wallpaper" or "view_image";
            if (needsApproval)
            {
                var details = call.Name == "run_shell" ? "PowerShell：\n" + arguments.GetProperty("script").GetString() +
                    "\n\n超时上限：" + (arguments.TryGetProperty("timeout_seconds", out var seconds) ? seconds.GetInt32() : 60) + "秒"
                    : call.Name is "write_file" or "edit_file" ? FileDetails(call.Name, arguments)
                    : JsonSerializer.Serialize(arguments, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                if (path is not null) details = "实际路径：" + path + "\n\n" + details;
                if (call.Name == "view_image") details += "\n\n将图片缩略图上传到Aurora网关及DeepSeek，用于看图分析。";
                else if (_desktop is not null && !NativeToolCatalog.DesktopCreationTools.Contains(call.Name)) details = await _desktop.DescribeAsync(call.Name, arguments, token) + details;
                if (_approve is null || !await _approve(new(userRequest, call.Name, details), token))
                    return new(call.Id, false, "用户未批准本次Aurora工具操作，未执行。后续工具和组件修改已停止。");
            }
            token.ThrowIfCancellationRequested();
            // Revalidate after UI approval; never retain a path decision across an await.
            if (path is not null) _paths.Resolve(path);
            if (call.Name == "view_image")
            {
                _recovery?.RecordIrreversible("看图请求：图片可能已上传网关和模型，无法撤回远程副作用");
                var image = _wallpaper!.Preview(path!);
                token.ThrowIfCancellationRequested();
                var result = new LocalToolResult(call.Id, true, JsonSerializer.Serialize(new { path, image.Width, image.Height, model_can_see_image = true }), image);
                LocalTools.ValidateHistory([new([call], [result])]);
                return result;
            }
            if (call.Name is "run_shell" or "open_url" or "invoke_control" or "set_control_value" or "fetch_url" or "search_wallpapers" or "download_image")
                _recovery?.RecordIrreversible("工具 " + call.Name + "：无法可靠逆转终端、网络或其他应用的副作用");
            if (call.Name == "capture_window") _recovery?.RecordIrreversible("本地截图产物：独立工具进程产生的截图文件未纳入文件回放，恢复时保留");
            var output = call.Name switch
            {
                "list_files" or "read_file" or "write_file" or "edit_file" or "search_files" => await FileTools.ExecuteAsync(call.Name, path!, arguments, _paths, token, _recovery),
                "run_shell" => await ShellTool.RunAsync(path!, arguments, token),
                "fetch_url" => await WebTool.FetchAsync(_http, arguments.GetProperty("url").GetString()!, token),
                "search_wallpapers" => await WallpaperTools.SearchAsync(_wallhavenHttp, arguments, token),
                "download_image" => await WallpaperTools.DownloadAsync(WebTool.Url(arguments.GetProperty("url").GetString()!).Host == "w.wallhaven.cc" ? _wallhavenHttp : _http,
                    _paths, _wallpaper!, arguments.GetProperty("url").GetString()!, token, _recovery),
                "image_info" => JsonSerializer.Serialize(_wallpaper!.Inspect(path!)),
                "analyze_wallpaper" => _wallpaper!.Analyze(path!, arguments.GetProperty("position").GetString()!),
                "set_wallpaper" => await _wallpaper!.SetAsync(path!, arguments.GetProperty("position").GetString()!, token),
                _ => _desktop is null ? throw new InvalidOperationException("当前运行环境没有接入Windows桌面工具。")
                    : await _desktop.ExecuteAsync(call.Name, arguments, token)
            };
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(output) || output.Length > 16384) throw new InvalidDataException("工具结果长度无效，未报告成功。");
            return new(call.Id, true, output);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return new(call.Id, false, "Aurora网络工具超时，未报告成功，后续操作停止。"); }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or
            JsonException or HttpRequestException or System.ComponentModel.Win32Exception or TimeoutException or KeyNotFoundException or System.Runtime.InteropServices.COMException)
        {
            // Expected errors only. File/command content is returned deliberately by tools,
            // but exception stacks, environment and arbitrary provider bodies are not.
            return new(call.Id, false, "Aurora工具未完成：" + error.Message[..Math.Min(500, error.Message.Length)]);
        }
        finally { try { if (_disposed) _desktop?.Reset(); } finally { _execution.Release(); } }
    }
    private static string FileDetails(string tool, JsonElement arguments) => tool == "write_file"
        ? "覆盖已有文件：" + (arguments.GetProperty("overwrite").GetBoolean() ? "允许" : "不允许") + "\n\n文件内容：\n" + arguments.GetProperty("content").GetString()
        : "唯一匹配原文：\n" + arguments.GetProperty("old_text").GetString() + "\n\n替换为：\n" + arguments.GetProperty("new_text").GetString();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _closing.Cancel(); _http.Dispose(); if (!ReferenceEquals(_wallhavenHttp, _http)) _wallhavenHttp.Dispose();
        if (_execution.Wait(0)) { _desktop?.Reset(); _execution.Release(); }
    }
}
