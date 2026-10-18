using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Aurora.ControlApi;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;

namespace ClearDesk.Desktop;

internal static class ControlApiProbe
{
    private sealed class Planner : IPlanner
    {
        internal string LastRequest = "";
        public Task<ActionPlan> PlanAsync(string text, DesktopState state, ScreenArea screen, CancellationToken cancellation)
        { LastRequest = text; return Task.FromResult(new ActionPlan("API reply", [])); }
    }
    private sealed class External : IExternalActions
    {
        public Task<string> ExecuteAsync(DesktopAction action, DesktopState state, ScreenArea screen, CancellationToken cancellation) => throw new InvalidOperationException("No external desktop action is executed by this fixture.");
    }
    private sealed class Desktop : IDesktopToolAdapter
    {
        private bool _observed;
        internal int Resets;
        public bool VisualToolsAvailable => true;
        public void Reset() { _observed = false; Resets++; }
        public Task<string> ExecuteAsync(string tool, JsonElement arguments, CancellationToken cancellation)
        {
            if (tool == "inspect_window") { _observed = true; return Task.FromResult("{\"elements\":[{\"id\":\"element-1\"}]}"); }
            if (tool == "invoke_control" && _observed) return Task.FromResult("{\"invoked\":true}");
            throw new InvalidOperationException("No retained observation");
        }
    }
    internal static async Task RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>(); MainWindow? window = null; WidgetHost? widgets = null;
        LocalControlApiController? manager = null; ProjectConversationHub? hub = null;
        var desktops = new Dictionary<string, Desktop>(); var approvals = new List<ToolApproval>();
        TaskCompletionSource<bool>? approvalWait = null;
        TaskCompletionSource? approvalStarted = null;
        var allowSafeSave = false;
        void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        try
        {
            var root = Path.Combine(output, "data"); var screen = new ScreenArea(0,0,1280,800);
            widgets = new(new TestMusicViewSource(), new DesktopLayer());
            var planner = new Planner(); var controller = new DesktopController(new(1,0,[]),screen,new StateStore(root,screen),widgets,new External());
            window = new(controller, widgets, planner, screen, "", new AgentVariantPreferences(root)); window.SelectAgentVariant(AgentVariant.Light,false);
            Application.Current.MainWindow = window; window.Show();
            var policy = new ToolApprovalPolicy((_,_)=>Task.CompletedTask); policy.SetEnabled(true); window.BindToolApproval(policy);
            async Task<bool> Approve(ToolApproval operation, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); approvals.Add(operation);
                if (operation.Tool == "run_shell" && approvalWait is not null)
                { approvalStarted!.TrySetResult(); return await approvalWait.Task.WaitAsync(token); }
                return allowSafeSave && operation.Tool == "results.save";
            }
            hub = new(Path.Combine(root,"pro"),Path.Combine(output,"project"),controller,screen,null,(_,_)=>new(planner),window.DesktopOperations);
            window.BindProjectConversations(hub);
            async Task<ApiToolSession> Factory(ApiTarget target,string id,CancellationToken token)
            {
                var desktop = new Desktop(); desktops[id] = desktop;
                var workRoot=Path.Combine(root,"api-tools",id);
                var workspace=Path.Combine(output,"tools",id);
                var work = target.Mode=="pro" ? new Aurora.Work.WorkWorkspace(workRoot,workspace) : null;
                NativeToolRuntime Create(Func<ToolApproval,CancellationToken,Task<bool>> prompt)
                {
                    var runtime=new NativeToolRuntime(workRoot,prompt,desktop:desktop,protectedRoots:[root],approvalPolicy:policy,workspaceRoot:workspace,work:work);
                    runtime.BindWork(id,"API fixture",target.Mode=="pro",id[..8]); return runtime;
                }
                return await ApiToolSession.OpenAsync(id,target,Create,Approve,()=>Task.CompletedTask,token);
            }
            manager = new(root,()=>new DesktopApiBackend(window.Dispatcher,window.CreateApiOperations(root,Approve),Factory));
            window.BindControlApi(manager);
            await manager.StartSavedAsync();
            Check(!manager.Enabled && !File.Exists(manager.ConnectionPath),"API defaults off without creating a credential or listener");
            await manager.SetEnabledAsync(true);
            using var connection=JsonDocument.Parse(File.ReadAllText(manager.ConnectionPath));
            var secret=connection.RootElement.GetProperty("token").GetString()!;
            using var client=new HttpClient { BaseAddress=new(manager.Endpoint) };
            Check((await client.GetAsync("/v1/info")).StatusCode==HttpStatusCode.Unauthorized,"desktop composition still requires authentication");
            client.DefaultRequestHeaders.Authorization=new("Bearer",secret);
            async Task<JsonElement> Call(string name,object args,object? target=null)
            {
                using var response=await client.PostAsync("/v1/operations",new StringContent(ApiJson.Element(new { operation=name, arguments=args, target }).GetRawText(),Encoding.UTF8,"application/json"));
                if(response.StatusCode!=HttpStatusCode.Accepted) throw new InvalidOperationException("Submission failed: "+name+" "+await response.Content.ReadAsStringAsync());
                var initial=JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                var id=initial.GetProperty("id").GetString();
                for(var i=0;i<300;i++)
                {
                    var result=JsonDocument.Parse(await client.GetStringAsync("/v1/jobs/"+id)).RootElement.Clone();
                    if(result.GetProperty("state").GetString() is "failed" or "cancelled" or "succeeded")return result;
                    await Task.Delay(20);
                }
                throw new InvalidOperationException("Job did not finish: "+name);
            }
            var capabilities=JsonDocument.Parse(await client.GetStringAsync("/v1/capabilities?mode=light")).RootElement;
            File.WriteAllText(Path.Combine(output,"capabilities.json"),capabilities.GetRawText());
            var names=capabilities.EnumerateArray().Select(x=>x.GetProperty("name").GetString()).ToHashSet();
            var nativeNames=NativeToolCatalog.DefinitionsFor(true,browser:true,visual:true,task:true,organization:true,work:true,largeFiles:true)
                .Select(x=>ApiJson.Schema(x).GetProperty("function").GetProperty("name").GetString());
            Check(nativeNames.All(name=>names.Contains("tools."+name)),"every registered native tool has a discoverable schema");
            Check(Actions.Kinds.All(kind=>names.Contains("desktop."+kind)),"every Core desktop action is registered without a second allowlist");
            Check(!names.Contains("approvals.approve")&&!names.Contains("approvals.enable"),"no API endpoint can approve danger or enable one-click approval");
            Check(!names.Any(name => name is not null && name.StartsWith("approvals.") && name is not ("approvals.status" or "approvals.settings.open")),
                "API exposes no operation for selecting full access or changing permission mode");
            var permissionStatus = await Call("approvals.status", new { });
            Check(permissionStatus.GetProperty("result").GetProperty("permission_mode").GetString() == "automatic" &&
                !permissionStatus.GetProperty("result").GetProperty("full_access_enabled").GetBoolean(), "API reports the real automatic mode without granting full access");
            policy.SetMode(ClearDesk.GatewayProtocol.ToolPermissionMode.FullAccess);
            permissionStatus = await Call("approvals.status", new { });
            Check(permissionStatus.GetProperty("result").GetProperty("full_access_enabled").GetBoolean() &&
                !permissionStatus.GetProperty("result").GetProperty("local_confirmation_required_for_risk").GetBoolean(), "read-only API status accurately reflects locally selected full access");
            policy.SetEnabled(true);
            var light=new { mode="light" };
            var open=await Call("tools.session.open",new{},light); var session=open.GetProperty("result").GetProperty("tool_session_id").GetString()!;
            var target=new { mode="light",tool_session_id=session };
            await Call("tools.write_file",new {path="sample.txt",content="hello",overwrite=false},target);
            var read=await Call("tools.read_file",new {path="sample.txt"},target);
            Check(read.GetProperty("state").GetString()=="succeeded" && read.GetProperty("result").GetProperty("output").GetString()!.Contains("hello"),"HTTP file operations use the real protected native runtime");
            await Call("tools.inspect_window",new { window=123 },target);
            var invoke=await Call("tools.invoke_control",new { element="element-1" },target);
            Check(invoke.GetProperty("state").GetString()=="succeeded" && desktops[session].Resets==1,"separate HTTP calls retain the same request-local observations");
            var denied=await Call("tools.run_shell",new {script="Set-Content './must-not-exist.txt' x; Format-Volume -DriveLetter Z",working_directory="."},target);
            Check(denied.GetProperty("state").GetString()=="failed" && approvals.Last().Risk.Length>0 &&
                !File.Exists(Path.Combine(open.GetProperty("result").GetProperty("workspace").GetString()!,"must-not-exist.txt")),"a dangerous API command is denied before any source executes");
            var protectedRead=await Call("tools.read_file",new {path=manager.ConnectionPath},target);
            Check(protectedRead.GetProperty("state").GetString()=="failed" && !protectedRead.GetRawText().Contains(secret),"API credentials remain protected from file tools");
            using(var wrong=await client.PostAsync("/v1/operations",new StringContent(ApiJson.Element(new{
                operation="tools.read_file",arguments=new{path="sample.txt"},target=new{mode="pro",tool_session_id=session}}).GetRawText(),Encoding.UTF8,"application/json")))
                Check(wrong.StatusCode==HttpStatusCode.Conflict,"tool session identity cannot be reused in another target");
            approvalWait=new(TaskCreationOptions.RunContinuationsAsynchronously); approvalStarted=new(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var waiting=await client.PostAsync("/v1/operations",new StringContent(ApiJson.Element(new{operation="tools.run_shell",
                arguments=new{script="node render-check.js",working_directory="."},target}).GetRawText(),Encoding.UTF8,"application/json")))
            {
                var waitingId=JsonDocument.Parse(await waiting.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
                await approvalStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var state=JsonDocument.Parse(await client.GetStringAsync("/v1/jobs/"+waitingId)).RootElement;
                Check(state.GetProperty("state").GetString()=="awaiting_user","native approval is attributed to the current job and exposes real waiting state");
                await client.PostAsync("/v1/jobs/"+waitingId+"/cancel",null);
                for(var i=0;i<100;i++)
                {
                    state=JsonDocument.Parse(await client.GetStringAsync("/v1/jobs/"+waitingId)).RootElement;
                    if(state.GetProperty("state").GetString()=="cancelled")break; await Task.Delay(20);
                }
                Check(state.GetProperty("state").GetString()=="cancelled","cancelling a pending native confirmation stops its actual request");
            }
            approvalWait=null;approvalStarted=null;
            var first=hub.Store.SelectedChat;
            var created=await Call("conversations.new",new {project_id=hub.Store.Projects[0].Id});
            var chatId=created.GetProperty("result").GetProperty("id").GetString()!;
            Check(hub.Store.SelectedChat==first,"creating an API conversation leaves current selection intact");
            window.Request.Text="keep draft";
            var reply=await Call("chat.send",new {text="hello"},new {mode="pro",conversation_id=chatId});
            Check(reply.GetProperty("state").GetString()=="succeeded" && planner.LastRequest.StartsWith(GatewayPlanner.ExternalRequestPrefix) &&
                window.SelectedVariant==AgentVariant.Light && window.Request.Text=="keep draft","background Pro requests preserve Light mode and draft and identify external provenance");
            var lightReply=await Call("chat.send",new{text="light hello"},light);
            Check(lightReply.GetProperty("state").GetString()=="succeeded" && window.Request.Text=="keep draft" &&
                planner.LastRequest.StartsWith(GatewayPlanner.ExternalRequestPrefix),"Light API requests preserve the local draft and external provenance");
            var source=Path.Combine(output,"safe-source.txt");var destination=Path.Combine(output,"safe-copy.txt");File.WriteAllText(source,"real file bytes");
            var saveArgs=new{address=new Uri(source).AbsoluteUri,path=destination,overwrite=false};
            var deniedSave=await Call("results.save",saveArgs,light);
            Check(deniedSave.GetProperty("state").GetString()=="failed"&&!File.Exists(destination),"denied result save performs no write");
            allowSafeSave=true;var saved=await Call("results.save",saveArgs,light);allowSafeSave=false;
            Check(saved.GetProperty("state").GetString()=="succeeded"&&File.ReadAllText(destination)=="real file bytes","approved result save uses real file copying");
            File.WriteAllText(source,"replacement");var conflict=await Call("results.save",saveArgs,light);
            Check(conflict.GetProperty("state").GetString()=="failed"&&File.ReadAllText(destination)=="real file bytes","overwrite false preserves an existing result file");
            var desktopResult=await Call("desktop.set_clock_count",new {revision=controller.Snapshot.Revision,count=1},light);
            Check(desktopResult.GetProperty("state").GetString()=="succeeded" && controller.Snapshot.Widgets.Count(w=>w.Kind=="clock")==1,"real desktop actions commit through the shared controller");
            var stale=await Call("desktop.set_clock_count",new{revision=0,count=2},light);
            Check(stale.GetProperty("state").GetString()=="failed"&&controller.Snapshot.Widgets.Count(w=>w.Kind=="clock")==1,"stale desktop revision causes no extra side effects");
            await Call("tools.session.close",new{},target);
            Check(desktops[session].Resets>1,"closing a tool session releases retained observations");
            var apiWindow=new ControlApiWindow(manager) { Owner=window }; apiWindow.Show(); await Task.Delay(100);
            apiWindow.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)apiWindow.ActualWidth*2,(int)apiWindow.ActualHeight*2,192,192,PixelFormats.Pbgra32); bitmap.Render(apiWindow);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(output,"api-settings.png")))png.Save(file);apiWindow.Close();
            var oldToken=manager.Token;await manager.RotateAsync();
            Check(manager.Enabled && manager.Token!=oldToken,"local token rotation revokes the old instance");
            await manager.SetEnabledAsync(false);
            Check(!manager.Enabled && !File.Exists(manager.ConnectionPath),"disable drains resources and removes the owning connection file");
            await manager.StopAsync();
            try { await manager.SetEnabledAsync(true); Check(false,"closed API must not restart"); }
            catch(ApiException error) { Check(error.Code=="closing"&&!manager.Enabled,"shutdown prevents late re-enablement"); }
            File.WriteAllText(Path.Combine(output,"checks.json"),JsonSerializer.Serialize(checks,new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error){File.WriteAllText(Path.Combine(output,"error.txt"),error.ToString());}
        finally
        {
            if(manager is not null)await manager.StopAsync();window?.Close();hub?.Dispose();widgets?.Dispose();
            Application.Current.Shutdown(File.Exists(Path.Combine(output,"error.txt"))?1:0);
        }
    }
}
