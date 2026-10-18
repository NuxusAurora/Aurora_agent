using System.Text.Json;
using ClearDesk.GatewayProtocol;
using Aurora.Recovery;

namespace Aurora.Tools;

public sealed class NativeToolRuntime : INativeLocalToolRuntime, IDisposable
{
    public bool LargeFileToolsAvailable => true;
    public bool RecoverableErrorsAvailable => true;
    private readonly ToolPaths _paths;
    private readonly Func<ToolApproval, CancellationToken, Task<bool>>? _approve;
    private readonly ToolApprovalPolicy? _approvalPolicy;
    private readonly IDesktopToolAdapter? _desktop;
    private readonly IBrowserToolAdapter? _browser;
    private readonly InteractionVerification _verification = new();
    private readonly IWallpaperAdapter? _wallpaper;
    private readonly IDesktopOrganizationAdapter? _organization;
    private readonly Aurora.Work.WorkWorkspace? _work;
    private bool _workEnabled;
    private string _workRunId = "";
    public bool WorkToolsAvailable => _work is not null;
    public bool IsWorkTask(string id) => _work?.HasTask(id) == true;
    public string WorkContext => _workEnabled ? _work!.Context() : "";
    public void BindWork(string id, string goal, bool enabled, string runId = "") { _workEnabled = enabled && _work is not null; _workRunId = runId; if (_workEnabled) _work!.Bind(id, goal); }
    public bool IsWorkObservation(string uncertainTool, string uncertainId, string uncertainJson, string observationTool, string observationJson) =>
        _workEnabled && _work!.IsObservation(uncertainTool, uncertainId, uncertainJson, observationTool, observationJson);
    public void RequireWorkCompletion() { if (_workEnabled) _work!.RequireCompletion(); }
    public void SetWorkStatus(string status) { if (_workEnabled) _work!.SetStatus(status); }
    private readonly RecoveryJournal? _recovery;
    private readonly HttpClient _http;
    private readonly HttpClient _wallhavenHttp;
    private readonly CancellationTokenSource _closing = new();
    private readonly SemaphoreSlim _execution;
    private readonly SemaphoreSlim _requests = new(1);
    private bool _disposed;
    private readonly string? _approvalContext;
    public string Workspace => _paths.Workspace;
    public static string ValidateProjectWorkspace(string directory, IEnumerable<string> protectedRoots) => ToolPaths.ProjectWorkspace(directory, protectedRoots);
    public string WorkspaceRoot => Workspace;
    public bool DesktopCreationAvailable => _wallpaper is not null;
    public bool DesktopOrganizationAvailable => _organization is not null;
    public bool BrowserToolsAvailable => _browser is not null;
    public bool VisualToolsAvailable => _desktop?.VisualToolsAvailable == true && _wallpaper is not null;
    public string PendingVerification => _verification.Pending;
    public void ModelTurnCompleted() => _verification.ModelTurnCompleted();
    public void RestoreVerification(string value) => _verification.Restore(value);
    public static void ValidateArtifactPath(string workspace, string path)
    {
        if (!ToolPaths.Inside(Path.GetFullPath(path), Path.GetFullPath(workspace))) throw new UnauthorizedAccessException("工具产物必须保存在Aurora工作区。");
        ToolPaths.CheckLinks(path);
    }
    public static string ValidateFilePath(string dataRoot, IEnumerable<string> protectedRoots, string? workspace, string path)
        => new ToolPaths(dataRoot, protectedRoots, workspace).Resolve(path);
    public async Task<IAsyncDisposable> OpenRequestAsync(CancellationToken cancellation)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _closing.Token);
        await _requests.WaitAsync(lifetime.Token);
        try { _desktop?.Reset(); _browser?.Reset(); _organization?.Reset(); _verification.Reset(); return new RequestScope(this); }
        catch { _requests.Release(); throw; }
    }
    private sealed class RequestScope(NativeToolRuntime owner) : IAsyncDisposable
    {
        private bool _closed;
        public ValueTask DisposeAsync()
        {
            if (!_closed) { _closed = true; try { owner._desktop?.Reset(); owner._browser?.Reset(); owner._organization?.Reset(); owner._verification.Reset(); } finally { owner._requests.Release(); } }
            return ValueTask.CompletedTask;
        }
    }
    public NativeToolRuntime(string dataRoot, Func<ToolApproval, CancellationToken, Task<bool>>? approve = null,
        IDesktopToolAdapter? desktop = null, IEnumerable<string>? protectedRoots = null, HttpMessageHandler? webHandler = null, IWallpaperAdapter? wallpaper = null, RecoveryJournal? recovery = null, IBrowserToolAdapter? browser = null, IDesktopOrganizationAdapter? organization = null, ToolApprovalPolicy? approvalPolicy = null, Aurora.Work.WorkWorkspace? work = null,
        string? workspaceRoot = null, string? approvalContext = null, SemaphoreSlim? executionGate = null)
    {
        _paths = new(dataRoot, protectedRoots, workspaceRoot); _approvalContext = approvalContext; _execution = executionGate ?? new(1);
        _approve = approve; _desktop = desktop; _wallpaper = wallpaper; _recovery = recovery; _browser = browser;
        _organization = organization;
        _work = work;
        if (work is not null && !string.Equals(work.WorkspaceRoot, _paths.Workspace, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("工作成果存储必须与本机工具工作区一致。");
        _approvalPolicy = approvalPolicy;
        _http = new(webHandler ?? WebTool.CreateHandler())
            { Timeout = TimeSpan.FromSeconds(20) };
        // Only the fixed trusted wallpaper service uses the user's system proxy.
        // Arbitrary fetch/download targets retain the existing direct, DNS-pinned transport.
        _wallhavenHttp = webHandler is not null ? _http : new HttpClient(new SocketsHttpHandler
            { AllowAutoRedirect = false, UseCookies = false, UseProxy = true, Credentials = null, DefaultProxyCredentials = null })
            { Timeout = TimeSpan.FromSeconds(30) };
    }
    public async Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation)
        => await ExecuteAsync(userRequest, call, cancellation, null);
    public async Task<LocalToolResult> ExecuteAsync(string userRequest, LocalToolCall call, CancellationToken cancellation, Action<LocalToolStage>? progress)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _closing.Token);
        var token = lifetime.Token;
        token.ThrowIfCancellationRequested();
        progress?.Invoke(LocalToolStage.Waiting);
        await _execution.WaitAsync(token);
        var executionStarted = false;
        try
        {
            token.ThrowIfCancellationRequested();
            progress?.Invoke(LocalToolStage.Preparing);
            LocalTools.ValidateCalls([call]); NativeToolCatalog.ValidateMode([call], true, DesktopCreationAvailable, BrowserToolsAvailable, VisualToolsAvailable, organization: DesktopOrganizationAvailable, work: _workEnabled);
            if (string.IsNullOrWhiteSpace(userRequest)) throw new ArgumentException("工具缺少原始用户请求。");
            var arguments = NativeToolCatalog.Arguments(call);
            var path = arguments.TryGetProperty("path", out var value) ? _paths.Resolve(value.GetString()!) : null;
            if (call.Name == "run_shell") path = _paths.Resolve(arguments.GetProperty("working_directory").GetString()!);
            // Confirm the exact operation; the model cannot approve its own call.
            var needsApproval = (path is null && !NativeToolCatalog.IsWork(call.Name)) || path is not null && !_paths.IsWorkspace(path) || NativeToolCatalog.IsBrowser(call.Name) || call.Name is "run_shell" or "set_wallpaper" or "view_image";
            if (needsApproval)
            {
                var details = call.Name == "run_shell" ? "PowerShell：\n" + arguments.GetProperty("script").GetString() +
                    "\n\n超时上限：" + (arguments.TryGetProperty("timeout_seconds", out var seconds) ? seconds.GetInt32() : 60) + "秒"
                    : call.Name is "write_file" or "edit_file" ? FileDetails(call.Name, arguments)
                    : JsonSerializer.Serialize(arguments, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                if (path is not null) details = "实际路径：" + path + "\n\n" + details;
                if (call.Name == "view_image") details += "\n\n将图片缩略图上传到Aurora网关及DeepSeek，用于看图分析。";
                else if (call.Name == "browser_upload") details = await _browser!.DescribeAsync(call.Name, arguments, token) + details + "\n\n将此文件交给网页；提交表单仍需另一项操作确认。";
                else if (NativeToolCatalog.IsBrowser(call.Name)) details = await _browser!.DescribeAsync(call.Name, arguments, token) + details;
                else if (NativeToolCatalog.IsOrganization(call.Name)) details = _organization!.Describe(call.Name, arguments) + details;
                else if (_desktop is not null && !NativeToolCatalog.IsWork(call.Name) && !NativeToolCatalog.DesktopCreationTools.Contains(call.Name)) details = await _desktop.DescribeAsync(call.Name, arguments, token) + details;
                var risk = _approvalPolicy is null ? new ToolRiskAssessment("") : call.Name == "run_shell"
                    ? await ShellRiskInspection.InspectAsync(path!, arguments.GetProperty("script").GetString()!, token)
                    : new ToolRiskAssessment(ToolApprovalPolicy.SevereRisk(call.Name, details, path));
                var operation = new ToolApproval(userRequest, call.Name, details, risk.Message, _approvalContext) { RiskLevel = risk.Level };
                Task<bool> Confirm(ToolApproval value, CancellationToken pending)
                {
                    pending.ThrowIfCancellationRequested();
                    progress?.Invoke(LocalToolStage.AwaitingApproval);
                    return _approve!(value, pending);
                }
                var allowed = _approvalPolicy is not null
                    ? await _approvalPolicy.ApproveAsync(operation, needsApproval, _approve is null ? null : Confirm, token)
                    : _approve is not null && await Confirm(operation, token);
                if (!allowed)
                    return new(call.Id, false, "用户未批准本次Aurora工具操作，未执行。后续工具和组件修改已停止。", FailureKind: "denied");
            }
            token.ThrowIfCancellationRequested();
            // Revalidate after UI approval; never retain a path decision across an await.
            if (path is not null) _paths.Resolve(path);
            if (call.Name == "run_shell" && !Directory.Exists(path)) throw new DirectoryNotFoundException("终端工作目录不存在，请先查找实际项目目录。");
            if (call.Name == "browser_upload")
            {
                if (!File.Exists(path) || new FileInfo(path!).Length > 20 * 1024 * 1024) throw new IOException("上传文件不存在或超过20MiB限制。");
                arguments = JsonSerializer.SerializeToElement(new { tab = arguments.GetProperty("tab").GetString(), element = arguments.GetProperty("element").GetString(), path });
            }
            executionStarted = true;
            progress?.Invoke(LocalToolStage.Executing);
            token.ThrowIfCancellationRequested();
            if (call.Name == "view_image")
            {
                _recovery?.RecordIrreversible("看图请求：图片可能已上传网关和模型，无法撤回远程副作用");
                var image = _wallpaper!.Preview(path!);
                token.ThrowIfCancellationRequested();
                var result = new LocalToolResult(call.Id, true, JsonSerializer.Serialize(new { path, image.Width, image.Height, model_can_see_image = true }), image);
                LocalTools.ValidateHistory([new([call], [result])]);
                _verification.Uploaded(path!);
                return result;
            }
            if (NativeToolCatalog.IsVisual(call.Name) && arguments.TryGetProperty("frame", out var frame))
            {
                var source = await _desktop!.VisualSourceAsync(frame.GetString()!, token) ?? throw new InvalidOperationException("窗口画面已失效，请重新观测。");
                _verification.RequireSeen(source);
                if (call.Name == "verify_visual") _verification.RequirePostAction(source);
            }
            if (NativeToolCatalog.ChangesInteraction(call.Name) || call.Name is "browser_open" or "browser_navigate" or "browser_history")
                _recovery?.RecordIrreversible("交互工具 " + call.Name + "：其他应用或网站的副作用无法可靠逆转");
            if (call.Name is "run_shell" or "open_url" or "invoke_control" or "set_control_value" or "fetch_url" or "search_wallpapers" or "download_image")
                _recovery?.RecordIrreversible("工具 " + call.Name + "：无法可靠逆转终端、网络或其他应用的副作用");
            if (call.Name == "capture_window") _recovery?.RecordIrreversible("本地截图产物：独立工具进程产生的截图文件未纳入文件回放，恢复时保留");
            var output = NativeToolCatalog.IsWork(call.Name) ? await Task.Run(() => ExecuteWork(call.Name, call.Id, arguments, path, token), token) :
                NativeToolCatalog.IsOrganization(call.Name) ? await _organization!.ExecuteAsync(call.Name, arguments, token) : NativeToolCatalog.IsBrowser(call.Name) ? await _browser!.ExecuteAsync(call.Name, arguments, token) : call.Name switch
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
            if (NativeToolCatalog.IsBrowser(call.Name) || NativeToolCatalog.IsVisual(call.Name) || call.Name == "invoke_control") _verification.Record(call.Name, output);
            return new(call.Id, true, output);
        }
        catch (FileEditConflictException error)
        { return new(call.Id, false, error.Message, FailureKind: "edit_conflict"); }
        catch (FileWriteConflictException error)
        { return new(call.Id, false, error.Message, FailureKind: "file_conflict"); }
        catch (ShellCommandException error)
        { return new(call.Id, false, error.Output, FailureKind: "command_failed"); }
        catch (Aurora.Work.WorkInputException error)
        { return new(call.Id, false, error.Message, FailureKind: "input_error"); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return new(call.Id, false, "读取超时，未取得有效结果；请根据任务调整后继续。", FailureKind: ToolFailurePolicy.IsReadOnly(call.Name) ? "read_error" : "timeout"); }
        catch (OperationCanceledException) { throw; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or
            JsonException or HttpRequestException or System.ComponentModel.Win32Exception or TimeoutException or KeyNotFoundException or System.Runtime.InteropServices.COMException)
        {
            // Expected errors only. File/command content is returned deliberately by tools,
            // but exception stacks, environment and arbitrary provider bodies are not.
            return new(call.Id, false, "Aurora工具未完成：" + error.Message[..Math.Min(500, error.Message.Length)], FailureKind:
                PolicyError(error) ? "policy" : !executionStarted ? "input_error" : ToolFailurePolicy.IsReadOnly(call.Name) ? "read_error" :
                error is FileNotFoundException or DirectoryNotFoundException ? "unavailable" : error is TimeoutException ? "timeout" : "execution");
        }
        finally { try { if (_disposed) { _desktop?.Reset(); _organization?.Reset(); } } finally { _execution.Release(); } }
    }
    private static bool PolicyError(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
            if (current is UnauthorizedAccessException || current is System.ComponentModel.Win32Exception { NativeErrorCode: 5 } || current.HResult == unchecked((int)0x80070005)) return true;
        return false;
    }
    private static string FileDetails(string tool, JsonElement arguments) => tool == "write_file"
        ? "覆盖已有文件：" + (arguments.GetProperty("overwrite").GetBoolean() ? "允许" : "不允许") + "\n\n文件内容：\n" + arguments.GetProperty("content").GetString()
        : "唯一匹配原文：\n" + arguments.GetProperty("old_text").GetString() + "\n\n替换为：\n" + arguments.GetProperty("new_text").GetString();
    private string ExecuteWork(string name, string callId, JsonElement args, string? path, CancellationToken token)
    {
        string Text(string key) => args.GetProperty(key).GetString()!;
        return name switch
        {
            "work_define" => _work!.Define(Text("definition")),
            "work_stage" => _work!.Stage(args.GetProperty("stage").GetInt32(), Text("status"), Text("note")),
            "read_office" => _work!.ReadSource(path!, args.GetProperty("start").GetInt32(), args.GetProperty("count").GetInt32()),
            "read_pdf" => Aurora.Work.PdfSource.Read(path!, args.GetProperty("start").GetInt32(), args.GetProperty("count").GetInt32(), token),
            "create_office" => _work!.Produce(Text("name"), Text("file_name"), Text("content"), null, token, _workRunId + "_" + callId),
            "edit_office" => _work!.Produce(Text("name"), Text("file_name"), Text("content"), path, token, _workRunId + "_" + callId),
            "list_artifacts" => _work!.Context(),
            "inspect_artifact" => _work!.ReadSource(_work.ArtifactPath(Text("artifact")), args.GetProperty("start").GetInt32(), args.GetProperty("count").GetInt32()),
            "inspect_operation" => _work!.InspectOperation(Text("operation_id")),
            "review_artifact" => _work!.Review(Text("artifact"), token),
            "export_artifact" => ExportArtifact(Text("artifact"), path!, token),
            _ => throw new InvalidDataException("没有注册工作工具。")
        };
    }
    private string ExportArtifact(string id, string path, CancellationToken token)
    { _work!.Export(id, _paths.Resolve(path), token); return JsonSerializer.Serialize(new { path, sha256 = Aurora.Work.OfficeEngine.Hash(path), saved = true }); }
    public async Task ExportFromWindowAsync(string id, string destination, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, _closing.Token);
        var cancellation = lifetime.Token;
        await _execution.WaitAsync(cancellation);
        try
        {
            var path = _paths.Resolve(destination);
            var goal = _work?.Snapshot?.Goal ?? throw new InvalidOperationException("没有工作成果。");
            if (_approve is null || !await _approve(new(goal, "另存成果", "实际路径：" + path + "\n成果：" + id + "\n不覆盖已有文件。", Context: _approvalContext), cancellation))
                throw new InvalidOperationException("未批准另存，未写入文件。");
            cancellation.ThrowIfCancellationRequested();
            _work.Export(id, _paths.Resolve(path), cancellation);
        }
        finally { _execution.Release(); }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _closing.Cancel(); _http.Dispose(); if (!ReferenceEquals(_wallhavenHttp, _http)) _wallhavenHttp.Dispose();
        if (_execution.Wait(0)) { _desktop?.Reset(); _organization?.Reset(); _execution.Release(); }
    }
}
