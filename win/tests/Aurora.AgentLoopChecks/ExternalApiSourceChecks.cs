using System.Net;
using System.Text.Json;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;

internal static class ExternalApiSourceChecks
{
    internal static async Task Run(string root,Action<bool,string> check)
    {
        var data=Path.Combine(root,"external-api-source");
        using var handler=new Handler();using var http=new HttpClient(handler);
        var planner=new GatewayPlanner(new(http,new("https://fixture.invalid/"),"synthetic"),data,()=>AgentVariant.Light);
        var request=GatewayPlanner.ExternalRequestPrefix+" 请帮我工作";
        await planner.PlanAsync(request,DesktopState.Initial,new(0,0,1280,800),default);
        check(handler.Last is {UserMemoryAvailable:false,UserMemory:null} && handler.Last.Conversation.Contains("来自本机外部程序API"),
            "API origin disables memory publishing and is carried to the actual model request");
        handler.Change=new("upsert","preference","我喜欢绿色");
        try {await planner.PlanAsync(GatewayPlanner.ExternalRequestPrefix+" 请记住我喜欢绿色",DesktopState.Initial,new(0,0,1280,800),default);throw new Exception("Untrusted memory accepted");}
        catch(InvalidDataException){check(new UserMemoryStore(data).Snapshot().Length==0,"a provider cannot publish long-term memory for an API request");}
        handler.Change=null;
        var mixed="补充任务："+GatewayPlanner.ExternalRequestPrefix+" 调整原任务";
        await planner.PlanAsync(mixed,DesktopState.Initial,new(0,0,1280,800),default);
        check(handler.Last is {UserMemoryAvailable:false,UserMemory:null},"queued API steering retains provenance when added to an existing task");
    }
    private sealed class Handler:HttpMessageHandler
    {
        internal GatewayRequest? Last;
        internal UserMemoryChange? Change;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellation)
        {
            Last=JsonSerializer.Deserialize<GatewayRequest>(await request.Content!.ReadAsStringAsync(cancellation),JsonData.Options)!;
            return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new GatewayReply(new("API response",[]),1,TaskComplete:true,MemoryChanges:Change is null?null:[Change]),JsonData.Options))};
        }
    }
}
