using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Aurora.Gateway;
using Aurora.Tools;
using Aurora.Work;
using ClearDesk.Core;
using ClearDesk.Desktop;
using ClearDesk.GatewayProtocol;
using Microsoft.Extensions.DependencyInjection;

internal static class OrdinaryRecoveryChecks
{
    public static async Task Run(string root)
    {
        Directory.CreateDirectory(root);var checks=new List<string>();
        void Check(bool value,string label){if(!value)throw new Exception(label);checks.Add(label);Console.WriteLine("PASS "+label);}
        using var runtime=new NativeToolRuntime(Path.Combine(root,"runtime"),(_,_)=>Task.FromResult(true));
        var missing=new LocalToolCall("missing","read_file","{\"path\":\"absent.txt\"}");
        var result=await runtime.ExecuteAsync("读取项目文件",missing,default);
        Check(!result.Success&&ToolFailurePolicy.Inspect([new([missing],[result])]).CanUseTools,"missing read is feedback for correction rather than terminal failure");
        File.WriteAllText(Path.Combine(runtime.Workspace,"existing.txt"),"original");
        var write=new LocalToolCall("write","write_file","{\"path\":\"existing.txt\",\"content\":\"new\",\"overwrite\":false}");
        var conflict=await runtime.ExecuteAsync("修改项目文件",write,default);
        Check(!conflict.Success&&ToolFailurePolicy.Inspect([new([write],[conflict])]).CanUseTools&&File.ReadAllText(Path.Combine(runtime.Workspace,"existing.txt"))=="original","existing target can be reread without blind overwrite");
        void Reject(Action action,string label)
        { try { action(); throw new Exception("Expected rejection: "+label); } catch(Exception error) when(error is InvalidDataException or ArgumentException) { Check(true,label); } }
        var command=new LocalToolCall("command","run_shell","{\"working_directory\":\"project\",\"script\":\"exit 1\",\"timeout_seconds\":5}");
        var commandFailure=new LocalToolResult(command.Id,false,"diagnostics",FailureKind:"command_failed");
        LocalToolTurn[] pending=[new([command],[commandFailure])];
        LocalTools.ValidateHistory(pending);
        LocalToolCall Read(string path)=>new("observe","read_file",JsonSerializer.Serialize(new{path}));
        Check(ToolFailurePolicy.Inspect(pending) is {CanUseTools:true,PendingCommand:not null},"completed failed command permits scoped recovery");
        foreach(var path in new[]{"other/file.txt","project-other/file.txt","project/../secret.txt","C:/secret.txt"})
            Reject(()=>ToolFailurePolicy.ValidateNext(pending,[Read(path)]),"unrelated observation rejected: "+path);
        ToolFailurePolicy.ValidateNext(pending,[Read("project/result.txt")]);
        Check(!ToolFailurePolicy.Inspect(pending.Append(new([Read("project/result.txt")],[new("observe",true,"actual")]))).NeedsObservation,"successful scoped observation clears command gate");
        foreach(var kind in new[]{"denied","policy","execution","timeout"})
            Check(!ToolFailurePolicy.Inspect([new([command],[commandFailure with{FailureKind=kind}])]).CanUseTools,"terminal boundary retained: "+kind);
        Reject(()=>LocalTools.ValidateHistory([new([write],[conflict with{FailureKind="read_error"}])]),"read failure cannot be forged for mutation");
        var journal=new TaskJournal(Path.Combine(root,"journal"));journal.Start("command");journal.Before(command);journal.After(commandFailure,"");
        var restored=new TaskJournal(Path.Combine(root,"journal"));restored.Resume();
        Check(restored.Current?.NeedsObservation==true&&!restored.IsFreshObservation(Read("other/result.txt"),runtime.Workspace)&&restored.IsFreshObservation(Read("project/result.txt"),runtime.Workspace),"command recheck survives restart and retains directory scope");
        using(var first=JsonDocument.Parse("{\"reasoning_content\":\"private\",\"tool_calls\":[{\"id\":\"one\",\"function\":{\"name\":\"read_file\",\"arguments\":\"{}\"}}]}"))
        using(var second=JsonDocument.Parse("{\"reasoning_content\":\"changed\",\"tool_calls\":[{\"id\":\"two\",\"function\":{\"name\":\"read_file\",\"arguments\":\"{}\"}}]}"))
        {
            var correction=GatewayCorrections.Create("invalid_tool_arguments",first.RootElement);
            Check(GatewayCorrections.Valid(correction)&&correction.Fingerprint==GatewayCorrections.Create("invalid_tool_arguments",second.RootElement).Fingerprint,"unchanged invalid proposal fingerprint ignores IDs and private reasoning");
            Check(!GatewayCorrections.Valid(correction with{Fingerprint="x"})&&!GatewayCorrections.Valid(correction with{Code="execute_anyway"})&&!GatewayCorrections.Valid(correction with{Tool="unknown"}),"correction feedback accepts only closed validated data");
        }
        var work=new WorkWorkspace(Path.Combine(root,"work"));work.Bind(Guid.NewGuid().ToString("N"),"create report");
        try{work.Define("{}");throw new Exception("Expected work validation");}catch(WorkInputException){Check(work.Snapshot?.Stages.Length==0,"invalid work definition is correctable without state mutation");}
        if(OperatingSystem.IsWindows())
        {
            var shell=new LocalToolCall("shell","run_shell",JsonSerializer.Serialize(new{working_directory=".",script="[IO.File]::WriteAllText('partial.txt','retained'); Write-Output ('x' * 2000); [Console]::Error.WriteLine('TAIL-DIAGNOSTIC'); exit 7",timeout_seconds=10}));
            var failed=await runtime.ExecuteAsync("test command recovery",shell,default);
            using var diagnostic=JsonDocument.Parse(failed.Output);
            Check(!failed.Success&&failed.FailureKind=="command_failed"&&diagnostic.RootElement.GetProperty("exit_code").GetInt32()==7&&diagnostic.RootElement.GetProperty("stderr").GetString()!.Contains("TAIL-DIAGNOSTIC")&&failed.Output.Length>500,"nonzero command retains structured stdout stderr and actual exit code");
            Check(File.ReadAllText(Path.Combine(runtime.Workspace,"partial.txt"))=="retained"&&diagnostic.RootElement.GetProperty("effects_may_remain").GetBoolean(),"failed command reports and preserves partial effects for observation");
            var timed=await runtime.ExecuteAsync("test timeout",shell with{Id="timed",Instruction=JsonSerializer.Serialize(new{working_directory=".",script="Write-Output 'before-timeout'; Start-Sleep -Seconds 10",timeout_seconds=3})},default);
            using var timeout=JsonDocument.Parse(timed.Output);
            Check(timed.FailureKind=="command_failed"&&timeout.RootElement.GetProperty("timed_out").GetBoolean()&&timeout.RootElement.GetProperty("stdout").GetString()!.Contains("before-timeout"),"terminated command timeout retains diagnostics for recovery");
            using var cancellation=new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            try{await runtime.ExecuteAsync("cancel",shell with{Id="cancel",Instruction=JsonSerializer.Serialize(new{working_directory=".",script="Start-Sleep -Seconds 10",timeout_seconds=20})},cancellation.Token);throw new Exception("Expected cancellation");}
            catch(OperationCanceledException){Check(true,"user cancellation is never converted to automatic retry");}
        }
        using(var web=new NativeToolRuntime(Path.Combine(root,"web"),(_,_)=>Task.FromResult(true),webHandler:new WebFailure()))
        {
            var fetch=new LocalToolCall("fetch","fetch_url","{\"url\":\"https://example.com/\"}");
            var failed=await web.ExecuteAsync("read web",fetch,default);
            Check(failed.FailureKind=="read_error","HTTP read failure is correctable feedback");
            var denied=await web.ExecuteAsync("read web",fetch with{Id="private",Instruction="{\"url\":\"http://127.0.0.1/\"}"},default);
            Check(denied.FailureKind=="policy"&&!ToolFailurePolicy.Inspect([new([fetch],[denied with{Id=fetch.Id}])]).CanUseTools,"private network policy remains terminal");
        }
        foreach(var mode in new[]{"missing","invalid","incomplete","resumed","repeated"})
        {
            var directory=Path.Combine(root,mode);using var provider=new Provider(mode);
            await using var app=Aurora.Gateway.Program.Build(new(Path.Combine(directory,"gateway"),TokenLedger.Secret(),TokenLedger.Secret(),new("https://provider.invalid/")),upstream:provider);
            app.Urls.Clear();app.Urls.Add("http://127.0.0.1:0");await app.StartAsync();
            try
            {
                var token=app.Services.GetRequiredService<TokenLedger>().Issue(new("recovery fixture",10000000,1,["pro"]));using var http=new HttpClient();
                using var tools=new NativeToolRuntime(Path.Combine(directory,"runtime"));File.WriteAllText(Path.Combine(tools.Workspace,"actual.txt"),"verified-content");
                if(mode=="resumed")
                {
                    var oldEdit=new LocalToolCall("old_edit","edit_file","{\"path\":\"actual.txt\",\"old_text\":\"missing\",\"new_text\":\"corrected\"}");
                    var failure=await tools.ExecuteAsync("read actual.txt",oldEdit,default);
                    var oldTask=new TaskJournal(Path.Combine(directory,"planner"));oldTask.Start("read actual.txt");oldTask.Before(oldEdit);oldTask.After(failure,"");oldTask.Set("interrupted");
                }
                var planner=new GatewayPlanner(new(http,new(app.Urls.Single()),token.Token),Path.Combine(directory,"planner"),()=>AgentVariant.Pro,tools:tools);
                if(mode=="repeated")
                {
                    try{await planner.PlanAsync("read actual.txt",DesktopState.Initial,new(0,0,1600,1000),default,_=>{});throw new Exception("Expected stalled correction");}
                    catch(InvalidOperationException error){Check(error.Message.Contains("相同的未修正"),"identical uncorrected proposal stops repeated billing despite changed call ID");}
                    Check(provider.Turns==2,"stalled invalid proposal has no blind retry loop");
                }
                else
                {
                    var plan=await planner.PlanAsync(mode=="resumed"?"继续任务":"read actual.txt",DesktopState.Initial,new(0,0,1600,1000),default,_=>{});
                    Check(plan.Reply=="verified"&&provider.Turns==3,"HTTP model corrects "+mode+" and continues original task");
                    Check(!planner.ToolExecutionSummary.Contains("未完成"),"recovered "+mode+" leaves no false final failure summary");
                }
            }
            finally{await app.StopAsync();}
        }
        File.WriteAllText(Path.Combine(root,"ordinary-recovery.json"),JsonSerializer.Serialize(new{passed=checks.Count,checks}));
    }
    private sealed class Provider(string mode):HttpMessageHandler
    {
        public int Turns;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellation)
        {
            if(ModelMetadataFixture.IsRequest(request))return Task.FromResult(ModelMetadataFixture.Reply());
            var turn=Turns++;
            object choice;
            if(mode=="resumed"&&turn==0)choice=new{finish_reason="tool_calls",message=new{content=(string?)null,tool_calls=new[]{new{id="directory_probe",type="function",function=new{name="list_files",arguments="{\"path\":\".\"}"}}}}};
            else if(mode=="incomplete"&&turn==0)choice=new{finish_reason="stop",message=new{content=(string?)null}};
            else if(turn<2||mode=="repeated")
            {
                var arguments=(mode is "invalid" or "repeated")&&(turn==0||mode=="repeated")?"{}":JsonSerializer.Serialize(new{path=turn==0?"absent.txt":"actual.txt"});
                choice=new{finish_reason="tool_calls",message=new{content=(string?)null,tool_calls=new[]{new{id="call_"+turn,type="function",function=new{name="read_file",arguments}}}}};
            }
            else choice=new{finish_reason="stop",message=new{content="{\"reply\":\"verified\",\"actions\":[],\"task_complete\":true,\"memory_changes\":[]}"}};
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(new{choices=new[]{choice},usage=new{prompt_tokens=1,completion_tokens=1,total_tokens=2}})});
        }
    }
    private sealed class WebFailure:HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellation)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)); }
}
