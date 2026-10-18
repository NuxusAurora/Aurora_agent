using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using Aurora.ControlApi;
using Aurora.Tools;
using ClearDesk.GatewayProtocol;
using ClearDesk.Core;

namespace ClearDesk.Desktop;

public partial class MainWindow
{
    internal Dictionary<string, ApiUiOperation> CreateApiOperations(string dataRoot,
        Func<ToolApproval, CancellationToken, Task<bool>> approve)
    {
        var operations = new Dictionary<string, ApiUiOperation>(StringComparer.Ordinal);
        void Add(string name, string description, JsonElement schema,
            Func<ApiRequest, ApiExecutionContext, CancellationToken, Task<object?>> execute, string interaction = "direct")
            => operations.Add(name, new(new(name, description, schema, interaction), execute, target => ApiUnavailable(name, target)));
        void Query(string name, string description, Func<ApiRequest, object?> read)
        {
            Add(name, description, DesktopApiBackend.EmptySchema, (r, _, t) => { t.ThrowIfCancellationRequested(); return Task.FromResult(read(r)); });
            operations[name] = operations[name] with { Definition = operations[name].Definition with { MayChangeState = false } };
        }
        static JsonElement Shape(params (string, object, bool)[] fields) => DesktopApiBackend.Shape(fields);
        static string Text(ApiRequest request, string name) => request.Arguments.GetProperty(name).GetString()!;
        ProjectConversationHub Hub() => _proProjectHub ?? throw new ApiException("unavailable", "项目会话尚未就绪。", 409);
        ConversationSession Chat(ApiRequest request)
        {
            if (request.Target is not { Mode: "pro", ConversationId: { } id }) throw new ApiException("invalid_target", "需要明确 Pro 对话。");
            if (!Hub().Store.Chats.Any(chat => chat.Id == id)) throw new ApiException("not_found", "对话不存在。", 404);
            return Hub().Get(id);
        }
        void Light(ApiRequest r)
        {
            if (r.Target is not { Mode: "light", ConversationId: null } || SelectedVariant != AgentVariant.Light)
                throw new ApiException("unavailable", "此操作需要当前处于 Light 模式；可先显式切换模式。", 409);
        }
        void Idle() { if (IsBusy || AnyRequestRunning || _messageClosed) throw new ApiException("busy", "请等当前任务结束。", 409); }
        object Account()
        {
            var settings = GatewaySettings.Load(dataRoot);
            return new { connected = settings is not null, username = settings?.Username, connection_kind = settings is null ? "none" : settings.Username is null ? "api_key" : "account" };
        }
        Query("application.status", "应用和版本状态", _ => new { version = ClientUpdates.CurrentVersion.ToString(), mode = SelectedVariant.ToString().ToLowerInvariant(), visible = IsVisible, busy = AnyRequestRunning });
        Query("projects.list", "读取真实项目目录", _ => Hub().Store.Projects);
        Add("projects.add", "登记本地项目目录", Shape(("directory", DesktopApiBackend.Text(2048), true)), (r, _, t) =>
        {
            t.ThrowIfCancellationRequested();
            var path = NativeToolRuntime.ValidateProjectWorkspace(Text(r, "directory"), App.ToolProtectedRoots().Append(dataRoot));
            return Task.FromResult<object?>(Hub().AddBackgroundProject(path));
        });
        Query("conversations.list", "读取项目对话目录", _ => new { chats = Hub().Store.Chats, selected_chat = Hub().Store.SelectedChat });
        Add("conversations.new", "创建后台对话，不切换当前会话", Shape(("project_id", DesktopApiBackend.Text(32), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); return Task.FromResult<object?>(Hub().NewBackgroundChat(Text(r, "project_id")).Definition); });
        Add("conversations.select", "显式选择 Pro 会话", DesktopApiBackend.EmptySchema, (r, _, t) =>
        { t.ThrowIfCancellationRequested(); var session = Chat(r); Hub().Select(session.Definition.Id); return Task.FromResult<object?>(session.Definition); });
        Add("conversations.rename", "保存对话标题", Shape(("title", DesktopApiBackend.Text(120), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); var session = Chat(r); Hub().RenameChat(session.Definition.Id, Text(r, "title")); return Task.FromResult<object?>(session.Definition); });
        Query("conversations.draft.get", "读取对话草稿和附件", r => { var chat = Chat(r); return new { text = chat.Draft, attachments = chat.Attachments }; });
        Add("conversations.draft.set", "保存指定对话草稿", Shape(("text", DesktopApiBackend.Text(), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); Chat(r).SetDraft(Text(r, "text")); return Task.FromResult<object?>(new { saved = true }); });
        Add("conversations.attachments.add", "登记对话附件，读取仍经过原工具审批", Shape(("path", DesktopApiBackend.Text(2048), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); var chat = Chat(r); if (chat.IsBusy) throw new ApiException("busy", "请等对话停止。", 409); chat.AddAttachment(Text(r, "path")); return Task.FromResult<object?>(chat.Attachments); });
        Add("conversations.attachments.remove", "移除指定附件引用", Shape(("id", DesktopApiBackend.Text(32), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); var chat = Chat(r); if (chat.IsBusy) throw new ApiException("busy", "请等对话停止。", 409); chat.RemoveAttachment(Text(r, "id")); return Task.FromResult<object?>(chat.Attachments); });
        Query("chat.status", "读取指定模式/会话的真实任务状态", r =>
        {
            if (r.Target?.Mode == "pro") { var chat = Chat(r); return new { busy = chat.IsBusy, status = chat.Status, task = chat.Planner.TaskStatus }; }
            Light(r); return new { busy = IsBusy, status = Status.Text, task = _planner.TaskStatus };
        });
        Add("chat.history", "分页读取指定会话的显示记录", Shape(("start", new { type = "integer", minimum = 0 }, false),
            ("count", new { type = "integer", minimum = 1, maximum = 1000 }, false)), (r, _, t) =>
        {
            t.ThrowIfCancellationRequested();
            IReadOnlyList<ChatMessage> history;
            if (r.Target?.Mode == "pro") history = Chat(r).History; else { Light(r); history = _chatHistory.ToArray(); }
            var start = r.Arguments.TryGetProperty("start", out var s) ? s.GetInt32() : 0;
            var count = r.Arguments.TryGetProperty("count", out var c) ? c.GetInt32() : 200;
            return Task.FromResult<object?>(new { total = history.Count, start, messages = history.Skip(start).Take(count).ToArray() });
        });
        foreach (var operation in new[] { "chat.send", "chat.steer" })
        {
            Add(operation, operation == "chat.send" ? "提交外部程序请求并等待实际结果" : "给当前任务补充要求；返回排队状态",
                Shape(("text", new { type = "string", minLength = 1 }, true)), async (r, c, t) =>
            {
                var text = GatewayPlanner.ExternalRequestPrefix + " " + Text(r, "text");
                if (r.Target?.Mode == "pro")
                {
                    var chat = Chat(r);
                    if (chat.IsBusy && r.Operation == "chat.send") throw new ApiException("busy", "对话正在运行，请使用 chat.steer。", 409);
                    void Changed(ConversationSession _, SessionChange change) { if (change.HasFlag(SessionChange.Status)) c.Report(chat.Status); }
                    chat.Changed += Changed;
                    try
                    {
                        var task = chat.RunAsync(text, "外部 API");
                        using var registration = t.Register(() => Dispatcher.BeginInvoke(() => { if (ReferenceEquals(chat.RunningTask, task)) chat.Cancel(); }));
                        var result = await task; t.ThrowIfCancellationRequested();
                        if (r.Operation == "chat.steer") return new { status = "submitted", conversation_id = chat.Definition.Id };
                        if (result.Plan is null) throw new ApiException("interrupted", "对话执行已中断，请读取当前状态。", 409);
                        return new ApiOutcome(new { result.Plan.Reply, report = result.Report, task_status = chat.Status }, result.Report?.Success ?? true);
                    }
                    finally { chat.Changed -= Changed; }
                }
                Light(r);
                if (_request is not null && r.Operation == "chat.send") throw new ApiException("busy", "Light 正在运行，请使用 chat.steer。", 409);
                ExternalActivity += c.Report;
                try
                {
                    var pending = RunRequestAsync(text); var owner = _request;
                    using var cancel = t.Register(() => Dispatcher.BeginInvoke(() => { if (ReferenceEquals(_request, owner)) owner?.Cancel(); }));
                    var response = await pending; t.ThrowIfCancellationRequested();
                    if (r.Operation == "chat.steer") return new { status = "submitted" };
                    if (response.Plan is null) throw new ApiException("interrupted", "请求已中断，请读取当前状态。", 409);
                    return new ApiOutcome(new { response.Plan.Reply, report = response.Report, task_status = Status.Text }, response.Report?.Success ?? true);
                }
                finally { ExternalActivity -= c.Report; }
            });
        }
        foreach (var operation in new[] { "chat.cancel", "chat.pause" })
            Add(operation, "停止指定模式/会话，保留已完成的外部影响", DesktopApiBackend.EmptySchema, (r, _, t) =>
            {
                t.ThrowIfCancellationRequested();
                if (r.Target?.Mode == "pro") { var chat = Chat(r); if (r.Operation == "chat.pause") chat.Planner.PauseTask(); else chat.Planner.CancelTask(); chat.Cancel(); }
                else { Light(r); if (r.Operation == "chat.pause") _planner.PauseTask(); else _planner.CancelTask(); _queuedSteering.Clear(); _request?.Cancel(); }
                return Task.FromResult<object?>(new { status = "cancellation_requested", effects_may_remain = true });
            });
        Add("chat.new", "开始新对话", DesktopApiBackend.EmptySchema, (r, _, t) =>
        {
            t.ThrowIfCancellationRequested();
            if (r.Target?.Mode == "pro") { var chat = Chat(r); return Task.FromResult<object?>(Hub().NewBackgroundChat(chat.Project.Id).Definition); }
            Light(r); Idle(); _planner.BeginTask(); ClearCurrentTranscript(); return Task.FromResult<object?>(new { started = true });
        });
        Query("desktop.state", "读取当前桌面快照和版本", _ => new { state = _controller.Snapshot, can_undo = _controller.CanUndo, screen = _screen });
        string FilePath(ApiRequest r, string path)
        {
            if (r.Target?.Mode == "pro")
                return NativeToolRuntime.ValidateFilePath(Chat(r).DataRoot, App.ToolProtectedRoots().Append(dataRoot),
                    NativeToolRuntime.ValidateProjectWorkspace(Chat(r).Project.Directory, App.ToolProtectedRoots().Append(dataRoot)), path);
            if (r.Target is not { Mode: "light", ConversationId: null }) throw new ApiException("invalid_target", "文件链接需要明确模式或项目会话。");
            return NativeToolRuntime.ValidateFilePath(AgentModePaths.DataRoot(dataRoot, AgentVariant.Light), App.ToolProtectedRoots().Append(dataRoot), null, path);
        }
        async Task Permit(string name, ApiRequest r, string risk, ApiExecutionContext c, CancellationToken t, ToolRiskLevel level = ToolRiskLevel.Unassessed)
        {
            async Task<bool> Prompt(ToolApproval operation,CancellationToken token)
            { c.AwaitingUser(); var accepted=await approve(operation,token);c.Report("已收到审批决定");return accepted; }
            if (_approvalPolicy is null || !await _approvalPolicy.ApproveAsync(new(GatewayPlanner.ExternalRequestPrefix,name,r.Arguments.GetRawText(),risk){RiskLevel=level},true,Prompt,t))
                throw new ApiException("denied","用户未批准。");
        }
        Add("results.copy", "复制文件或网址链接", Shape(("address",DesktopApiBackend.Text(2048),true)), (r,_,t)=>
        {
            t.ThrowIfCancellationRequested();var link=ResultLink.Parse(Text(r,"address"))??throw new ApiException("invalid_input","链接无效。");
            if(link.IsFile) link=link with {Address=FilePath(r,link.Address)};
            Clipboard.SetText(link.IsFile?new Uri(link.Address).AbsoluteUri:link.Address);return Task.FromResult<object?>(new{copied=true});
        });
        Add("results.open", "打开结果链接；启动请求不表示内容已验证", Shape(("address",DesktopApiBackend.Text(2048),true),
            ("external",new{type="boolean"},false),("new_window",new{type="boolean"},false)),async(r,c,t)=>
        {
            var link=ResultLink.Parse(Text(r,"address"))??throw new ApiException("invalid_input","链接无效。");
            if(link.IsFile) link=link with {Address=FilePath(r,link.Address)};
            await Permit("results.open",r,link.IsFile?"将使用本机程序打开文件或目录，请核对目标。":"",c,t);
            t.ThrowIfCancellationRequested();
            if(link.IsFile)
            {
                link=link with {Address=FilePath(r,link.Address)};
                if(!File.Exists(link.Address)&&!Directory.Exists(link.Address))throw new ApiException("not_found","文件不存在。",404);
            }
            if(link.IsFile || r.Arguments.TryGetProperty("external",out var external)&&external.GetBoolean())
            { using var launched=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.Address){UseShellExecute=true}); }
            else await ResultLinkBrowser.OpenAsync(link.Address,r.Arguments.TryGetProperty("new_window",out var separate)&&separate.GetBoolean());
            return new{status="launch_requested",content_verified=false};
        });
        Add("results.save", "另存为结果文件或下载链接，保护原文件并核验写入", Shape(("address",DesktopApiBackend.Text(2048),true),
            ("path",DesktopApiBackend.Text(2048),true),("overwrite",new{type="boolean"},true)),async(r,c,t)=>
        {
            var link=ResultLink.Parse(Text(r,"address"))??throw new ApiException("invalid_input","链接无效。");
            if(link.IsFile)link=link with{Address=FilePath(r,link.Address)};
            var path=FilePath(r,Text(r,"path"));var overwrite=r.Arguments.GetProperty("overwrite").GetBoolean();
            if(File.Exists(path)&&!overwrite)throw new ApiException("file_conflict","目标已存在，未覆盖。",409);
            var severe=ToolApprovalPolicy.SevereRisk("write_file","",path);
            await Permit("results.save",r,severe.Length>0?severe:"将复制或下载到指定位置，可能覆盖已有文件。",c,t,severe.Length>0?ToolRiskLevel.Severe:ToolRiskLevel.Unassessed);
            path=FilePath(r,path);if(link.IsFile)link=link with{Address=FilePath(r,link.Address)};
            if(link.IsFile&&string.Equals(path,link.Address,StringComparison.OrdinalIgnoreCase))return new{status="unchanged",path};
            _recovery?.RecordIrreversible("外部API链接另存为：完成的文件写入不保证可回滚");
            await ResultMessageView.SaveToAsync(link,path,t,overwrite);
            return new{status="saved",path,length=new FileInfo(path).Length};
        });
        var action = JsonNode.Parse(PlanSchema.Create(desktopCreation: true))!["properties"]!["actions"]!["items"]!;
        action["required"] = new JsonArray("kind");
        var actionSchema = JsonSerializer.SerializeToElement(action);
        Add("desktop.plan", "按版本整批校验并执行结构化桌面操作", Shape(("revision", new { type = "integer", minimum = 0 }, true),
            ("actions", new { type = "array", items = actionSchema, maxItems = 12 }, true)), async (r, c, t) =>
        {
            var actions = r.Arguments.GetProperty("actions").Deserialize<DesktopAction[]>(ApiJson.Options)!;
            return await ApiDesktopPlan(r, actions, c, t, approve);
        });
        foreach (var kind in Actions.Kinds)
        {
            var properties = action["properties"]!.AsObject().Where(p => p.Key != "kind").ToDictionary(p => p.Key, p => (object?)p.Value?.DeepClone());
            properties["revision"] = new { type = "integer", minimum = 0 };
            var schema = ApiJson.Schema(new { type = "object", additionalProperties = false, properties, required = new[] { "revision" } });
            Add("desktop." + kind, "执行受校验的桌面操作 " + kind, schema, async (r, c, t) =>
            {
                var node = JsonNode.Parse(r.Arguments.GetRawText())!.AsObject(); node.Remove("revision"); node["kind"] = kind;
                var single = JsonSerializer.Deserialize<DesktopAction>(node.ToJsonString(), ApiJson.Options)!;
                return await ApiDesktopPlan(r, [single], c, t, approve);
            });
        }
        Query("preferences.get", "读取界面个性化和窗口状态", _ => new { mode = SelectedVariant.ToString().ToLowerInvariant(), pinned = Topmost, personalization = _personalization?.For(_loginName) });
        Add("preferences.personalization.set", "保存昵称和颜色", Shape(("nickname", DesktopApiBackend.Text(), true), ("color", DesktopApiBackend.Text(9), true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); Idle(); if (_personalization is null) throw new ApiException("unavailable", "个性化尚未接入。", 409); _personalization.Save(_loginName, Text(r, "nickname"), Text(r, "color")); ApplyPersonalization(_loginName); return Task.FromResult<object?>(_personalization.For(_loginName)); });
        Add("preferences.mode.set", "显式切换 Light/Pro", Shape(("mode", new { type = "string", @enum = new[] { "light", "pro" } }, true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); Idle(); var target = Text(r, "mode") == "pro" ? AgentVariant.Pro : AgentVariant.Light; SelectAgentVariant(target, true); if (SelectedVariant != target) throw new ApiException("conflict", "模式未切换。", 409); return Task.FromResult<object?>(new { mode = Text(r, "mode") }); });
        Add("preferences.window_pin.set", "保存窗口置顶状态", Shape(("enabled", new { type = "boolean" }, true)), (r, _, t) =>
        { t.ThrowIfCancellationRequested(); var value = r.Arguments.GetProperty("enabled").GetBoolean(); _windowPin?.Save(value); Topmost = value; RefreshWindowPin(); return Task.FromResult<object?>(new { pinned = Topmost }); });
        foreach (var op in new[] { "ui.show", "ui.hide", "ui.chat.expand", "ui.chat.collapse" })
            Add(op, "调整 Aurora 可见界面", DesktopApiBackend.EmptySchema, (r, _, t) =>
            {
                t.ThrowIfCancellationRequested();
                if (r.Operation == "ui.show") { Show(); Activate(); }
                else if (r.Operation == "ui.hide") Hide();
                else { _historyExpanded = r.Operation.EndsWith("expand", StringComparison.Ordinal); _historyScrollToEnd = _historyExpanded; RefreshMessageExpansion(); }
                return Task.FromResult<object?>(new { visible = IsVisible, expanded = _historyExpanded });
            });
        Query("account.status", "读取脱敏账号连接状态", _ => Account());
        Query("approvals.status", "读取审批模式，不授予权限", _ => new { one_click_enabled = _approvalPolicy?.Enabled == true,
            full_access_enabled = _approvalPolicy?.Mode == ToolPermissionMode.FullAccess,
            permission_mode = _approvalPolicy?.Mode switch { ToolPermissionMode.FullAccess => "full_access", ToolPermissionMode.Automatic => "automatic", _ => "manual" },
            local_confirmation_required_for_risk = _approvalPolicy?.Mode != ToolPermissionMode.FullAccess });
        Query("recovery.summary", "读取恢复摘要，不提供恢复密码接口", _ => _recovery?.Summary);
        Query("updates.status", "读取当前和已发现的版本", _ => new { current = ClientUpdates.CurrentVersion.ToString(), available = _availableUpdate?.Version.ToString() });
        Add("updates.check", "从既有公开版本服务查询", DesktopApiBackend.EmptySchema, async (_, _, t) =>
        { if (_checkUpdateAvailability is null) throw new ApiException("unavailable", "更新未接入。", 409); var release = await _checkUpdateAvailability(t); t.ThrowIfCancellationRequested(); PublishUpdateAvailability(release); return new { current = ClientUpdates.CurrentVersion.ToString(), available = release?.Version.ToString() }; });
        foreach (var op in new[] { "account.login.open", "account.key.open", "account.logout.open" })
            Add(op, "打开原生账号流程并等待窗口关闭", DesktopApiBackend.EmptySchema, async (r, c, t) =>
            {
                Idle(); t.ThrowIfCancellationRequested();
                var previous = _connectionWindow;
                var window = OpenGatewayConnection(r.Operation == "account.login.open") ?? throw new ApiException("busy", "账号窗口当前不可用。", 409);
                if (r.Operation == "account.key.open") window.SelectMode(true);
                c.AwaitingUser("请在 Aurora 账号窗口完成操作");
                await ApiWaitWindow(window, previous is null, t);
                return new { interaction_closed = true, account = Account() };
            }, "local_ui");
        Add("quota.get", "查询当前账号真实额度", DesktopApiBackend.EmptySchema, async (_, _, t) =>
        {
            if (_readTokenReminder is null) throw new ApiException("unavailable", "额度查询尚未接入。", 409);
            var before = GatewaySettings.Load(dataRoot);
            var quota = await _readTokenReminder(t); t.ThrowIfCancellationRequested();
            if (GatewaySettings.Load(dataRoot) != before) throw new ApiException("conflict", "账号已更换，请重新查询。", 409);
            return quota is null ? null : new { quota.Label, quota.TokenLimit, quota.UsedTokens, quota.ReservedTokens, quota.ExpiresAt, quota.Revoked, reminder_threshold = quota.ReminderThreshold };
        });
        Add("account.quota.open", "打开账号额度面板", DesktopApiBackend.EmptySchema, async (_, _, t) =>
        {
            t.ThrowIfCancellationRequested(); await RefreshTokenReminderAsync(); t.ThrowIfCancellationRequested(); Show();
            var view = SelectedVariant == AgentVariant.Pro ? ProjectBrowser.Account : LightAccountTop;
            view.AccountPopup.IsOpen = true;
            return new { status = "interaction_opened" };
        }, "local_ui");
        Add("quota.reminder.hide", "隐藏本次额度提醒", DesktopApiBackend.EmptySchema, (_, _, t) =>
        { t.ThrowIfCancellationRequested(); _tokenReminderDismissed = true; TokenReminderPopup.IsOpen = false; return Task.FromResult<object?>(new { hidden = true }); });
        Add("quota.reminder.show", "按真实新额度恢复显示提醒", DesktopApiBackend.EmptySchema, async (_, _, t) =>
        { t.ThrowIfCancellationRequested(); _tokenReminderDismissed = false; await RefreshTokenReminderAsync(); t.ThrowIfCancellationRequested(); return new { visible = TokenReminderPopup.IsOpen }; });
        Query("chat.draft.get", "读取当前 Light 或指定 Pro 对话草稿", r =>
        { if (r.Target?.Mode == "pro") return new { text = Chat(r).Draft }; Light(r); return new { text = Request.Text }; });
        Add("chat.draft.set", "保存草稿，不能覆盖运行中的请求", Shape(("text", DesktopApiBackend.Text(), true)), (r, _, t) =>
        {
            t.ThrowIfCancellationRequested();
            if (r.Target?.Mode == "pro") Chat(r).SetDraft(Text(r, "text"));
            else { Light(r); Idle(); Request.Text = Text(r, "text"); if (_modeApplicationRoot is not null && !ModeDraft(AgentVariant.Light).TrySave(Request.Text)) throw new ApiException("save_failed", "草稿未保存。"); }
            return Task.FromResult<object?>(new { saved = true });
        });
        Add("ui.help.open", "显示 Light/Pro 说明", DesktopApiBackend.EmptySchema, async (_, c, t) =>
        {
            t.ThrowIfCancellationRequested(); Show(); c.AwaitingUser();
            var previous = _modeIntroductionWindow;
            if (previous is not null) { previous.Activate(); await ApiWaitWindow(previous, false, t); return new { interaction_closed = true }; }
            using var cancel = t.Register(() => Dispatcher.BeginInvoke(() => { if (previous is null) _modeIntroductionWindow?.Close(); }));
            if (!ShowModeIntroduction()) throw new ApiException("busy", "说明窗口未打开。", 409);
            t.ThrowIfCancellationRequested(); return new { interaction_closed = true };
        }, "local_ui");
        Add("approvals.settings.open", "显示审批开关供本人操作", DesktopApiBackend.EmptySchema, (_, _, t) =>
        { t.ThrowIfCancellationRequested(); Show(); MoreFunctionsMenu.PlacementTarget = MoreFunctions; MoreFunctionsMenu.IsOpen = true; return Task.FromResult<object?>(new { status = "interaction_opened" }); }, "local_ui");
        Add("updates.open", "打开原生更新窗口；安装仍须本人点击", DesktopApiBackend.EmptySchema, async (_, c, t) =>
        {
            Idle(); if (_createUpdateWindow is null || _connectionWindow is not null) throw new ApiException("unavailable", "更新窗口不可用。", 409);
            c.AwaitingUser("请在 Aurora 更新窗口操作");
            var previous = _updateWindow;
            if (previous is not null) { previous.Activate(); await ApiWaitWindow(previous, false, t); return new { interaction_closed = true, current_version = ClientUpdates.CurrentVersion.ToString() }; }
            using var registration = t.Register(() => Dispatcher.BeginInvoke(() => { if (previous is null) _updateWindow?.Close(); }));
            if (!OpenUpdateWindow(null, true)) throw new ApiException("busy", "更新窗口未打开。", 409);
            t.ThrowIfCancellationRequested();
            return new { interaction_closed = true, current_version = ClientUpdates.CurrentVersion.ToString() };
        }, "local_ui");
        Add("recovery.open", "打开原生恢复流程；必须验证当前账号密码", DesktopApiBackend.EmptySchema, async (_, c, t) =>
        {
            Idle(); if (_recovery is null || _reloadRecovery is null || _connectionWindow is not null) throw new ApiException("unavailable", "恢复窗口不可用。", 409);
            c.AwaitingUser("请在 Aurora 恢复窗口验证账号密码");
            var previous = _recoveryWindow;
            if (previous is not null) { previous.Activate(); await ApiWaitWindow(previous, false, t); return new { interaction_closed = true, summary = _recovery.Summary }; }
            using var registration = t.Register(() => Dispatcher.BeginInvoke(() => { if (previous is null) _recoveryWindow?.Close(); }));
            if (!OpenRecovery(true)) throw new ApiException("busy", "恢复窗口未打开。", 409);
            t.ThrowIfCancellationRequested();
            return new { interaction_closed = true, summary = _recovery.Summary };
        }, "local_ui");
        foreach (var op in new[] { "application.exit", "application.restart" })
            Add(op, "请求退出/重启 Aurora，仍需本地确认", DesktopApiBackend.EmptySchema, async (r, c, t) =>
            {
                if (r.Operation == "application.restart" && _restartApplication is null) throw new ApiException("unavailable", "重启未接入。", 409);
                c.AwaitingUser();
                var approval = new ToolApproval(GatewayPlanner.ExternalRequestPrefix, r.Operation, r.Operation,
                    "外部程序请求退出或重启 Aurora，当前任务可能中断。") { RiskLevel = ToolRiskLevel.Unassessed };
                if (!await approve(approval, t)) throw new ApiException("denied", "用户未批准。");
                t.ThrowIfCancellationRequested(); c.Report("已批准，正在安排应用退出");
                // Return the accepted state before the dispatcher starts closing the host.
                _ = Dispatcher.BeginInvoke(() => { if (r.Operation == "application.restart") _restartApplication?.Invoke(); Close(); });
                return new { status = "exit_scheduled", completion_requires_instance_observation = true };
            }, "local_ui");
        return operations;
    }
    private async Task<object?> ApiDesktopPlan(ApiRequest request, DesktopAction[] actions, ApiExecutionContext context,
        CancellationToken cancellation, Func<ToolApproval, CancellationToken, Task<bool>> approve)
    {
        if (request.Target is not { Mode: "light", ConversationId: null }) throw new ApiException("invalid_target", "桌面操作需要 light 目标。");
        var revision = request.Arguments.GetProperty("revision").GetInt32();
        var plan = new ActionPlan("", actions);
        if (revision != _controller.Snapshot.Revision) throw new ApiException("revision_conflict", "桌面版本已变化，请先重新读取状态。", 409);
        // Preflight before prompting; controller repeats it under the shared gate.
        Actions.ValidateAndProject(_controller.Snapshot, plan, _screen);
        var risk = actions.Any(a => a.Kind == "quit") ? "外部程序请求退出 Aurora。" : "";
        var operation = new ToolApproval(GatewayPlanner.ExternalRequestPrefix, "desktop.plan", request.Arguments.GetRawText(), risk) { RiskLevel = ToolRiskLevel.Unassessed };
        async Task<bool> Prompt(ToolApproval value, CancellationToken token)
        { context.AwaitingUser(); var answer = await approve(value, token); context.Report("已收到审批决定"); return answer; }
        if (_approvalPolicy is null || !await _approvalPolicy.ApproveAsync(operation, true, Prompt, cancellation)) throw new ApiException("denied", "用户未批准。");
        var report = await _desktopOperations.ExecuteAsync(plan, revision, cancellation,
            GatewayPlanner.ExternalRequestPrefix + " " + request.Arguments.GetRawText() + " " +
                string.Join(" ", actions.Where(a => a.Kind == "import_lrc").Select(a => a.LrcPath)), context.Report);
        return new ApiOutcome(new { report.Success, report.Results, state = _controller.Snapshot, effects_may_remain = !report.Success }, report.Success);
    }
    private async Task ApiWaitWindow(Window window, bool ownsWindow, CancellationToken cancellation)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnClosed(object? sender, EventArgs e) => closed.TrySetResult();
        window.Closed += OnClosed;
        using var registration = cancellation.Register(() => Dispatcher.BeginInvoke(() => { if (ownsWindow) window.Close(); closed.TrySetCanceled(cancellation); }));
        try { await closed.Task; cancellation.ThrowIfCancellationRequested(); }
        finally { window.Closed -= OnClosed; }
    }
    private string? ApiUnavailable(string operation, ApiTarget? target)
    {
        if (operation.StartsWith("projects.") || operation.StartsWith("conversations.") ||
            operation.StartsWith("chat.") && target?.Mode == "pro")
        {
            if (_proProjectHub is null) return "项目会话尚未接入。";
            if (!operation.StartsWith("projects.") && operation is not ("conversations.list" or "conversations.new") &&
                (target?.ConversationId is not { } id || !_proProjectHub.Store.Chats.Any(chat => chat.Id == id))) return "需要存在的 Pro 对话。";
        }
        if (operation.StartsWith("chat.") && target?.Mode != "pro" &&
            (target is not { Mode: "light", ConversationId: null } || SelectedVariant != AgentVariant.Light)) return "需要明确当前 Light 或 Pro 会话。";
        if (operation.StartsWith("desktop.") && operation != "desktop.state" && target is not { Mode: "light", ConversationId: null }) return "桌面动作需要 light 目标。";
        if (operation.StartsWith("recovery.") && _recovery is null) return "恢复未接入。";
        if (operation is "updates.open" && _createUpdateWindow is null || operation is "updates.check" && _checkUpdateAvailability is null) return "更新未接入。";
        if (operation.StartsWith("account.") && operation != "account.status" && _gatewayDataRoot is null) return "账号入口未接入。";
        if (operation is "quota.get" && _readTokenReminder is null) return "额度查询未接入。";
        if (operation is "preferences.personalization.set" && _personalization is null) return "个性化未接入。";
        if (operation is "application.restart" && _restartApplication is null) return "重启未接入。";
        return null;
    }
}
