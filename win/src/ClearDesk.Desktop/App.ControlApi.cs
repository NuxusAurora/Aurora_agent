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
                if (target.Mode=="light" && target.ConversationId is not null) throw new ApiException("invalid_target","Light 不接受 Pro 对话。");
                var scopeRoot=Path.Combine(dataRoot,"control-api","sessions",id);
                var project=target.Mode=="pro"
                    ? _projectConversations?.Get(target.ConversationId ?? throw new ApiException("invalid_target","Pro 需要对话 ID。")).Project.Directory ?? throw new ApiException("unavailable","项目尚未接入。",409)
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Aurora","api-workspaces",id);
                project=NativeToolRuntime.ValidateProjectWorkspace(project,ToolProtectedRoots().Append(dataRoot));
                var light=target.Mode=="light";
                var browser=light?new BrowserTools(scopeRoot,project,Dispatcher):null;
                var work=light?null:new Aurora.Work.WorkWorkspace(scopeRoot,project); work?.LoadLatest();
                NativeToolRuntime CreateRuntime(Func<ToolApproval,CancellationToken,Task<bool>> prompt)
                {
                    var runtime=new NativeToolRuntime(scopeRoot,prompt,desktop:light?new IsolatedDesktopTools(project):null,
                    protectedRoots:ToolProtectedRoots().Append(dataRoot),wallpaper:light?wallpaper:null,recovery:_recovery,browser:browser,
                    organization:light?new DesktopOrganizationTools(entries,_looks!,Dispatcher,_recovery):null,work:work,
                    approvalPolicy:_toolApprovalPolicy,workspaceRoot:project,approvalContext:target.ConversationId,executionGate:_conversationTools);
                    runtime.BindWork(id,GatewayPlanner.ExternalRequestPrefix+" 原生工具工作",!light,id[..8]);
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
