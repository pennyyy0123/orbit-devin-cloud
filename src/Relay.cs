using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Hub {
    void Ask(string text,string thread,string repo,string model){
        if(!DevinBridge.Supported(model))throw new Problem("只支持 GPT-6.3 Astra 标准或持续推理。");
        text=text.Trim();repo=repo.Trim();
        if(text.Length<1||text.Length>12000)throw new Problem("请输入 1 至 12000 字的需求");
        if(locked||store.jobs.Count>=180)throw new Problem("记录不可写或达到 180 条上限，请先检查任务记录");
        if(repo!=""&&!Regex.IsMatch(repo,@"^[A-Za-z0-9_.-]{1,100}/[A-Za-z0-9_.-]{1,100}$"))throw new Problem("仓库格式为 owner/repo，暂时不用可留空");
        if(Regex.IsMatch(text,@"(?i)(-----BEGIN (?:RSA |OPENSSH |EC )?PRIVATE KEY-----|\b(?:ghp_|github_pat_|sk-proj-|AIza)[a-z0-9_-]{24,})"))throw new Problem("内容中疑似含密钥，已阻止发送。请移除后再试");
        var previous=thread==""?null:store.jobs.FirstOrDefault(x=>x.engine=="relay"&&!x.gptOnly&&x.thread==thread);
        if(thread!=""&&previous==null)throw new Problem("原对话已不存在，请新建对话");
        if(previous!=null&&(previous.status=="running"||previous.status=="queued"))throw new Problem("请先等这一轮结束，或新建对话");
        if(previous!=null&&(previous.gptOnly||previous.engine!="relay"))throw new Problem("旧任务为只读，无法发送");
        if(previous!=null)repo=previous.repo;
        CheckBalance();
        var j=new Entry{engine="relay",model=model,prompt=text,repo=repo,phase="queued",folder=Directory.CreateDirectory(Path.Combine(Root,"Relay")).FullName};
        j.thread=previous==null?j.id:thread;
        if(previous!=null){j.cloudId=previous.cloudId;j.sessionUrl=previous.sessionUrl;}
        store.jobs.Insert(0,j);
        if(!Save()){store.jobs.Remove(j);return;}
        desk.drafts.Remove(thread);input.Clear();SelectThread(j.thread);Pump();
    }
    async Task RunRelay(Entry j,Runner runner){
        Action<string,string,string> report=(step,value,sid)=>{
            if(ending||IsDisposed)return;
            Invoke(new Action(()=>{
                if(ending||active!=runner)return;
                if(step=="stream"){
                    j.result=value;
                    if(Visible&&desk.thread==j.thread)Stream(j);
                    return;
                }
                if(step=="dispatch")j.confirmedModel=value;
                if(sid!=""){j.cloudId=sid;j.sessionUrl=Runner.CloudLink(sid);}
                j.phase=step;
                if(!Save())throw new IOException("Could not save state");
                Sync();
            }));
        };
        string state="failed";
        string answer=await Task.Run(()=>runner.Relay(j,report,out state));
        if(ending)return;
        j.status=j.phase=state;j.result=answer;j.updated=DateTime.Now.ToString("HH:mm");
        active=null;Save();Sync();
        if(!Visible||!ContainsFocus)ring.ShowBalloonTip(4500,"Orbit · Devin Cloud",state=="done"?"Devin 已回复":"请查看云端任务状态",ToolTipIcon.Info);
        Pump();IdleCheck();
    }
}
partial class Runner {
    public static string CloudLink(string id){
        if(!Regex.IsMatch(id??"",@"^(devin-)?[a-zA-Z0-9_-]{8,64}$"))return "";
        string link="https://app.devin.ai/sessions/"+(id.StartsWith("devin-")?id.Substring(6):id);
        return ValidSessionUrl(link)?link:"";
    }
    public string Relay(Entry j,Action<string,string,string> report,out string state){
        state="failed";
        bool dispatched=false;
        try{
            report("checking","","");
            Providers.Check();
            if(cancelled)throw new OperationCanceledException();
            report("connecting","","");
            string payload="仅在 Devin 云环境内处理用户原文，不上传本机文件。不要合并到主分支、部署、付费、删除已有数据或向外发送消息。需要这些操作时先向用户说明并等待确认。遵循指定的回复格式。"
                +(j.repo==""?"":"\n限定仓库："+j.repo)+"\n\n用户原文\n"+j.prompt;
            if(cancelled)throw new OperationCanceledException();
            using(var acp=new DevinBridge(()=>cancelled,report)){
                string reply=acp.Execute(j,payload,()=>dispatched=true);
                state="done";
                return reply;
            }
        }catch(OperationCanceledException){
            state="stopped";return dispatched?"已请求停止。请核对云端会话是否仍在执行。":"已停止，本轮未发送。";
        }catch(Exception ex){
            if(cancelled){state="stopped";return "已停止本地等待。请核对云端会话状态。";}
            string message=ex is Problem?ex.Message:"连接或保存失败，请检查客户端与网络。";
            if(dispatched&&j.cloudId!=""){
                try{
                    var cs=CloudSessions(15).FirstOrDefault(x=>x.id==j.cloudId);
                    if(cs!=null&&cs.reason!=""){j.sessionReason=cs.reason;message=ReasonText(cs.reason);}
                }catch{}
            }
            return message+(dispatched?"\n本轮可能已送达，请先打开原会话核对，系统不会重复提交。":"\n本轮没有向 Devin 发送任务。")+(j.result==""?"":"\n\n已收到的内容\n"+j.result);
        }
    }
}
