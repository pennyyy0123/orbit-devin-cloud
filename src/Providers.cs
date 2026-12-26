using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

using Dict = System.Collections.Generic.Dictionary<string,object>;

class Problem : Exception {
    public Problem(string msg):base(msg){}
}
static class Providers {
    public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AIQuotaTray");
    public static object At(this object o, params string[] keys){
        foreach(string k in keys){
            Dict d=o as Dict;
            if(d==null || !d.TryGetValue(k,out o)) return null;
        }
        return o;
    }
    static object Parse(string s){return new JavaScriptSerializer().DeserializeObject(s);}
    // Read only the existing Devin CLI login. Never follow a configurable host
    // or redirect with an authenticated body.
    static string Field(string text, string name){
        var m=System.Text.RegularExpressions.Regex.Match(text,
            "(?m)^[ \\t]*"+name+"[ \\t]*=[ \\t]*[\"']([^\"'\\r\\n]+)[\"']");
        return m.Success?m.Groups[1].Value:"";
    }
    public static string Check(){
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Devin","credentials.toml");
        if(!File.Exists(path))throw new Problem("请先在 Devin CLI 登录");
        string config=File.ReadAllText(path);
        string host=Field(config,"api_server_url").TrimEnd('/');
        if(!string.Equals(host,"https://server.codeium.com",StringComparison.OrdinalIgnoreCase))
            throw new Problem("不支持当前 Devin 服务器");
        string key=Field(config,"windsurf_api_key");
        if(string.IsNullOrWhiteSpace(key))throw new Problem("请先在 Devin CLI 登录");
        const string url="https://server.codeium.com/exa.seat_management_pb.SeatManagementService/GetUserStatus";
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Method="POST";req.ContentType="application/json";req.Accept="application/json";
        req.Headers["Connect-Protocol-Version"]="1";
        req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;
        req.AutomaticDecompression=DecompressionMethods.GZip | DecompressionMethods.Deflate;
        string version="1.149.1";
        string package=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    @"Programs\Devin\resources\app\package.json");
        try{
            if(File.Exists(package)){
                string v=Parse(File.ReadAllText(package)).At("version") as string;
                Version parsed;
                if(Version.TryParse(v,out parsed))version=parsed.ToString();
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        var data=new {metadata=new {apiKey=key,ideName="devin",ideVersion=version,
            extensionName="devin",extensionVersion=version,locale=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}};
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
        req.ContentLength=bytes.Length;
        try{
            using(var stream=req.GetRequestStream())stream.Write(bytes,0,bytes.Length);
            using(var res=(HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode!=200)throw new Problem("Devin 未返回账户状态");
                using(var reader=new StreamReader(res.GetResponseStream()))
                    return Inspect(reader.ReadToEnd());
            }
        }catch(WebException ex){
            using(var res=ex.Response as HttpWebResponse){
                int status=res==null?0:(int)res.StatusCode;
                if(status==401||status==403)throw new Problem("请重新登录 Devin CLI");
                if(status==429)throw new Problem("请求频繁，请稍后刷新");
                throw new Problem(status==0?"无法连接 Devin，请检查网络":"Devin 查询失败 · "+status);
            }
        }finally{Array.Clear(bytes,0,bytes.Length);}
    }
    public static string Inspect(string raw){
        var root=Parse(raw);
        string plan=root.At("userStatus","planStatus","planInfo","planName") as string;
        if(!string.Equals(plan,"Free",StringComparison.OrdinalIgnoreCase))throw new Problem("未确认 Devin Free 套餐。已暂停发送，请核对账号和活动资格。");
        object pp=root.At("userStatus","partnerProviders");
        foreach(var item in pp as object[]??new object[]{pp})
            if((item.At("partner") as string)=="PARTNER_PROVIDER_OPENAI"&&item.At("status","active")!=null)return "Free · 已关联 ChatGPT";
        throw new Problem("未检测到有效的 ChatGPT 关联。请到 Devin 连接设置核对。");
    }
}
