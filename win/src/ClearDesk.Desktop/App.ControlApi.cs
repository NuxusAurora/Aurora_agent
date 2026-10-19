using System.IO;
using Aurora.ControlApi;
using Aurora.Tools;
namespace ClearDesk.Desktop;

public partial class App
{
    private LocalControlApiController? _controlApi;
    private void BindControlApi(MainWindow window, string dataRoot, DockEntries entries, IWallpaperAdapter wallpaper)
    {
        async Task<ApiToolSession> Create(ApiTarget target, string id, CancellationToken cancellation)
        {
            return await Dispatcher.InvokeAsync(async () =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (target is not { Mode: "light", ConversationId: null }) throw new ApiException("invalid_target", "当前客户端仅支持 Light。");
                var scopeRoot=Path.Combine(dataRoot,"control-api","sessions",id);
                var project=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Aurora","api-workspaces",id);
                project=NativeToolRuntime.ValidateProjectWorkspace(project,ToolProtectedRoots().Append(dataRoot));
                var browser=new BrowserTools(scopeRoot,project,Dispatcher);
                NativeToolRuntime CreateRuntime(Func<ToolApproval,CancellationToken,Task<bool>> prompt)
                {
                    var runtime=new NativeToolRuntime(scopeRoot,prompt,desktop:new IsolatedDesktopTools(project),
                    protectedRoots:ToolProtectedRoots().Append(dataRoot),wallpaper:wallpaper,recovery:_recovery,browser:browser,
                    organization:new DesktopOrganizationTools(entries,_looks!,Dispatcher,_recovery),
                    approvalPolicy:_toolApprovalPolicy,workspaceRoot:project,approvalContext:target.ConversationId,executionGate:_conversationTools);
                    return runtime;
                }
                return await ApiToolSession.OpenAsync(id,target,CreateRuntime,ApproveToolAsync,
                    async()=>{ if(browser is not null) await Dispatcher.InvokeAsync(browser.Dispose); },cancellation);
            }).Task.Unwrap();
        }
        _controlApi=new(dataRoot,()=>new DesktopApiBackend(Dispatcher,window.CreateApiOperations(dataRoot,ApproveToolAsync),Create));
        window.BindControlApi(_controlApi); _=StartApiAsync();
    }
    private async Task StartApiAsync()
    { try { if(_controlApi is not null) await _controlApi.StartSavedAsync(); } catch { /* Existing client remains usable; settings show failure. */ } }
}
