using System;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

class Entry {
    public string id=Guid.NewGuid().ToString("N"),engine,prompt,folder,result="",status="queued",model="",account="",date=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),updated="",sessionUrl="",sessionReason="";
    public string thread="",cloudId="",phase="",brief="",repo="";
    public bool edit,gptOnly;
    public string confirmedModel="";
    public string effort="",modelHint="",levelHint="";
}
class CloudSession {
    public string id="",title="",url="",status="",reason="",reasonText="",created="",origin="",excerpt="";
    public DateTime createdUtc=DateTime.MinValue;
}
class CustomBenefit {
    public string key="",group="core",name="",symbol="tools",blurb="",how="",url="",guideUrl="",draft="",badge="",label="打开",openMode="browser";
}
class Store {
    public string gptModel="",gptLevel="";
    public string[] profiles={"Default","Profile 7","Profile 1"};
    public string[] labels={"p","o","b"};
    public string folder="",lastAlert="",legacyDraft="";
    public Dictionary<string,string> pro=new Dictionary<string,string>();
    public Dictionary<string,string> values=new Dictionary<string,string>();
    public List<CustomBenefit> customBenefits=new List<CustomBenefit>();
    public List<string> hiddenBenefits=new List<string>();
    public List<Entry> jobs=new List<Entry>();
}
partial class Runner {
    volatile bool cancelled;
    public void Cancel(){cancelled=true;}
    public static readonly string DevinPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Devin\resources\app\extensions\windsurf\devin\bin\devin.exe");
    public static string FindDevin(){
        if(File.Exists(DevinPath))return DevinPath;
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
            try{string p=Path.Combine(dir.Trim(' ','"'),"devin.exe");if(Path.IsPathRooted(p)&&File.Exists(p))return p;}catch{}
        }
        return DevinPath;
    }
    public static bool ValidSessionUrl(string url){
        return !string.IsNullOrEmpty(url)&&Regex.IsMatch(url,@"^https://app\.devin\.ai/sessions/[a-zA-Z0-9_-]{8,64}$");
    }
    public static string ReasonText(string reason){
        switch(reason??""){
            case "chatgpt_subscription_limit_reached":return "关联的 ChatGPT 订阅额度已用尽，Devin Cloud 已暂停此会话（即使仍有 $200 云端余额）。请等待 ChatGPT 额度重置后继续。";
            case "acu_limit_reached":
            case "out_of_credits":
            case "billing_limit_reached":return "Devin Cloud 额度或 ACU 上限已用尽，请到 Devin 官网核对活动余额与账单。";
            case "user_inactivity":return "云端会话因等待交互或超时已挂起，可在 Devin 官网继续。";
            case "rate_limit_exceeded":return "Devin Cloud 请求频率受限，请稍后重试。";
            case "":return "";
            default:return "云端会话状态原因："+reason;
        }
    }
    public static List<CloudSession> CloudSessions(int limit){
        string exe=FindDevin();
        if(!File.Exists(exe))throw new Problem("未找到 Devin CLI 客户端");
        var info=new ProcessStartInfo(exe,"acp --cloud"){
            WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
        };
        using(var p=Process.Start(info)){
            p.ErrorDataReceived+=(s,e)=>{};p.BeginErrorReadLine();
            try{
                var task=Task.Run(()=>{
                    p.StandardInput.WriteLine(@"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""protocolVersion"":1,""clientCapabilities"":{},""clientInfo"":{""name"":""orbit"",""version"":""1.0""}}}");
                    p.StandardInput.Flush();
                    string line;
                    var ser=new JavaScriptSerializer{MaxJsonLength=16777216};
                    while((line=p.StandardOutput.ReadLine())!=null){
                        object msg=ser.DeserializeObject(line);
                        object idObj=msg.At("id");
                        string idStr=idObj==null?"":Convert.ToString(idObj);
                        if(idStr=="1"){
                            p.StandardInput.WriteLine(@"{""jsonrpc"":""2.0"",""id"":2,""method"":""session/list"",""params"":{}}");
                            p.StandardInput.Flush();
                        }else if(idStr=="2"){
                            if(msg.At("error")!=null)throw new Problem("无法读取 Devin 云端会话列表，请检查登录或网络");
                            var list=new List<CloudSession>();
                            foreach(object s in msg.At("result","sessions") as object[]??new object[0]){
                                if(list.Count>=limit)break;
                                string url=(s.At("_meta","cognition.ai/url") as string)??"";
                                if(!ValidSessionUrl(url))url="";
                                string reason=(s.At("_meta","cognition.ai/statusReason") as string)??"";
                                string status=(s.At("_meta","cognition.ai/sessionStatus") as string)??"";
                                string createdRaw=(s.At("_meta","cognition.ai/createdAt") as string)??"";
                                DateTime createdUtc=DateTime.MinValue;
                                string createdLocal="";
                                DateTimeOffset dto;
                                if(DateTimeOffset.TryParse(createdRaw,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.AssumeUniversal,out dto)){
                                    createdUtc=dto.UtcDateTime;
                                    createdLocal=dto.LocalDateTime.ToString("M/d HH:mm");
                                }
                                list.Add(new CloudSession{
                                    id=(s.At("sessionId") as string)??"",
                                    title=(s.At("title") as string)??"",
                                    url=url,
                                    status=status,
                                    reason=reason,
                                    reasonText=ReasonText(reason),
                                    created=createdLocal,
                                    createdUtc=createdUtc,
                                    origin=(s.At("_meta","cognition.ai/sessionOrigin") as string)??"",
                                    excerpt=(s.At("_meta","cognition.ai/messageExcerpts") as string)??""
                                });
                            }
                            return list;
                        }
                    }
                    throw new Problem("Devin 云端未返回会话列表");
                });
                if(Task.WaitAny(new Task[]{task},12000)<0)throw new Problem("读取 Devin 云端会话超时");
                return task.GetAwaiter().GetResult();
            }finally{
                try{p.StandardInput.Close();}catch{}
                try{if(!p.WaitForExit(1200))p.Kill();}catch{}
            }
        }
    }
}
