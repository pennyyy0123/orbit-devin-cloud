using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

// ACP over the signed-in CLI's standard I/O. Do not advertise local filesystem,
// shell or credential capabilities. Ignore history replay until this turn starts.
sealed class DevinBridge : IDisposable {
    readonly JavaScriptSerializer js=new JavaScriptSerializer{MaxJsonLength=16777216};
    readonly Func<bool> cancelled;
    readonly Action<string,string,string> onEvent;
    readonly StringBuilder body=new StringBuilder();
    Process child;
    StreamWriter writer;
    string session="";
    bool sent,denied;
    Stopwatch pulse=Stopwatch.StartNew();
    public DevinBridge(Func<bool> stop,Action<string,string,string> report){cancelled=stop;onEvent=report;}
    void Write(object msg){writer.WriteLine(js.Serialize(msg));writer.Flush();}
    void Check(){
        if(!cancelled())return;
        if(sent&&session!="")try{Write(new{jsonrpc="2.0",method="session/cancel",@params=new{sessionId=session}});}catch{}
        throw new OperationCanceledException();
    }
    void Notification(Map msg){
        string method=msg.At("method") as string;
        if(msg.At("id")!=null){
            if(method=="session/request_permission"){
                denied=true;Write(new{jsonrpc="2.0",id=msg["id"],result=new{outcome=new{outcome="cancelled"}}});
            }else Write(new{jsonrpc="2.0",id=msg["id"],error=new{code=-32601,message="Unsupported client request"}});
            return;
        }
        if(!sent||method!="session/update"||(string)msg.At("params","sessionId")!=session)return;
        object u=msg.At("params","update");
        if((string)u.At("sessionUpdate")!="agent_message_chunk"||(string)u.At("content","type")!="text")return;
        string s=u.At("content","text") as string;
        if(string.IsNullOrEmpty(s))return;
        body.Append(s);
        if(body.Length>96000)body.Remove(0,body.Length-96000);
        if(pulse.ElapsedMilliseconds>350){onEvent("stream",body.ToString(),"");pulse.Restart();}
    }
    object Request(int id,string method,object args,int seconds){
        Check();
        Write(new{jsonrpc="2.0",id,method,@params=args});
        var elapsed=Stopwatch.StartNew();
        while(true){
            Check();
            var line=child.StandardOutput.ReadLineAsync();
            while(!line.Wait(250)){
                Check();
                if(elapsed.Elapsed.TotalSeconds>seconds)throw new Problem("等待 Devin Cloud 超时。");
            }
            if(elapsed.Elapsed.TotalSeconds>seconds)throw new Problem("Devin 会话超时。");
            if(line.Result==null)throw new Problem("Devin Cloud 连接中断，请检查登录或网络。");
            var m=js.DeserializeObject(line.Result) as Map;
            if(m==null)continue;
            if(m.At("method")!=null){Notification(m);continue;}
            if(Convert.ToString(m.At("id"))!=id.ToString())continue;
            if(m.At("error")!=null){
                string detail=m.At("error","message") as string??"";
                if(detail.Contains("chatgpt_subscription_limit_reached"))throw new Problem(Runner.ReasonText("chatgpt_subscription_limit_reached"));
                if(detail.Contains("out_of_credits")||detail.Contains("billing_limit_reached"))throw new Problem(Runner.ReasonText("billing_limit_reached"));
                string why=method=="session/set_config_option"?"云端未允许切换 GPT 档位。请检查账号权限或新建云任务。":method=="session/load"?"无法续接原会话，未另开会话。":method=="session/new"?"无法创建会话，请检查 Devin 云端权益和登录。":"Devin 未完成请求，请检查登录、活动余额或权限。";
                throw new Problem(why+"（"+method+" · "+Convert.ToString(m.At("error","code"))+"）");
            }
            return m.At("result");
        }
    }
    // Only accept the two GPT variants advertised by the Cloud config picker.
    internal const string Standard="devin-gpt-6-3-astra",Persistent="devin-persistent-gpt-6-3-astra";
    internal static bool Supported(string model){return model==Standard||model==Persistent;}
    static object Option(object response,string id){
        return (response.At("configOptions") as object[]??new object[0]).FirstOrDefault(o=>o.At("id") as string==id);
    }
    static string Selected(object response,string id){
        return Option(response,id).At("currentValue") as string??"";
    }
    static void CheckPicker(object response,string target){
        if(!Supported(target))throw new Problem("仅允许已验证的 GPT 模型。");
        var versions=Option(response,"devin_version");
        var list=versions.At("options") as object[]??new object[0];
        var chosen=list.FirstOrDefault(v=>v.At("value") as string==target);
        if(chosen==null||(chosen.At("_meta","cognition.ai/provider") as string)!="openai")
            throw new Problem("当前云会话未提供所选 GPT 档位，可能已结束预览。没有改用其他模型。");
        if(Selected(response,"platform")!="linux")throw new Problem("未确认云端 Linux 环境，请核对活动适用的机器类型。");
        if(Selected(response,"devin_version")!=target&&!object.Equals(chosen.At("_meta","cognition.ai/toggleable"),true))
            throw new Problem("当前会话不能切换到所选 GPT 档位，请尝试新建任务。");
    }
    internal string Configure(Entry j){
        if(!Supported(j.model))throw new Problem("请选择支持的 GPT 推理强度。");
        object settings;
        var init=Start(j);
        if(j.cloudId==""){
            settings=Request(2,"session/new",new{cwd=j.folder,mcpServers=new object[0]},70);
            session=settings.At("sessionId") as string??"";
            if(Runner.CloudLink(session)=="")throw new Problem("未获得有效的会话编号。");
            onEvent("selecting","",session);
            if(Option(settings,"devin_version")==null&&object.Equals(init.At("agentCapabilities","loadSession"),true))
                settings=Request(4,"session/load",new{sessionId=session,cwd=j.folder,mcpServers=new object[0]},85);
        }else{
            session=j.cloudId;
            if(Runner.CloudLink(session)==""||!object.Equals(init.At("agentCapabilities","loadSession"),true))throw new Problem("当前客户端无法续接此会话。");
            settings=Request(2,"session/load",new{sessionId=session,cwd=j.folder,mcpServers=new object[0]},85);
            onEvent("selecting","",session);
        }
        Check();
        CheckPicker(settings,j.model);
        if(Selected(settings,"devin_version")!=j.model){
            settings=Request(5,"session/set_config_option",new{sessionId=session,configId="devin_version",value=j.model},45);
            CheckPicker(settings,j.model);
        }
        if(Selected(settings,"devin_version")!=j.model)
            throw new Problem("云端返回的 GPT 档位与所选不符，已阻止发送。");
        Check();
        return Selected(settings,"devin_version");
    }


    object Start(Entry j){
        string exe=Runner.FindDevin();
        if(!File.Exists(exe))throw new Problem("未找到 Devin CLI。");
        child=new Process{StartInfo=new ProcessStartInfo(exe,"acp --cloud"){
            WorkingDirectory=j.folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8}};
        Check();
        child.Start();child.ErrorDataReceived+=(s,e)=>{};child.BeginErrorReadLine();
        writer=new StreamWriter(child.StandardInput.BaseStream,new UTF8Encoding(false)){NewLine="\n"};
        var init=Request(1,"initialize",new{protocolVersion=1,clientCapabilities=new{},clientInfo=new{name="orbit",version="2.0"}},40);
        if(Convert.ToString(init.At("protocolVersion"))!="1")throw new Problem("云端连接版本不兼容。");
        return init;
    }
    public string Execute(Entry j,string text,Action before){
        string confirmed=Configure(j);
        Check();onEvent("dispatch",confirmed,session);Check();
        before();sent=true;
        var completed=Request(3,"session/prompt",new{sessionId=session,prompt=new[]{new{type="text",text=text}}},confirmed==Persistent?86700:7200);
        if(body.Length>0)onEvent("stream",body.ToString(),"");
        var stop=completed.At("stopReason") as string??"";
        if(denied)throw new Problem("Devin 请求额外权限，工作台未自动授权。请在原会话查看。");
        if(stop!="end_turn")throw new Problem(stop=="cancelled"?"Devin 已中断本轮。":"Devin 未正常完成，请查看原会话。");
        if(body.ToString().Trim()=="")throw new Problem("云端没有返回文本，请在原会话中查看结果。");
        return body.ToString().Trim();
    }
    public void Dispose(){
        try{if(writer!=null)writer.Dispose();}catch{}
        if(child!=null){
            try{if(!child.WaitForExit(1100))child.Kill();}catch{}
            child.Dispose();
        }
    }
}
