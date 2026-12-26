using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

partial class Hub:Form {
    public static readonly string Root=Path.Combine(Providers.Dir,"Orbit");
    readonly string file=Path.Combine(Root,"workspace.bin");
    readonly NotifyIcon ring;
    Store store=new Store();
    bool ending,locked;
    Runner active;
    readonly DeskState desk;
    public Action OnIdle;
    public Hub(NotifyIcon icon,DeskState state){
        ring=icon;desk=state;
        Text="Orbit · Devin Cloud";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
        var area=Screen.PrimaryScreen.WorkingArea;
        using(var g=CreateGraphics())scale=g.DpiX/96f;
        MinimumSize=new Size(Math.Min(area.Width,(int)(775*scale)),Math.Min(area.Height,(int)(580*scale)));
        Size=new Size(Math.Min(area.Width-30,(int)(1220*scale)),Math.Min(area.Height-38,(int)(850*scale)));
        CenterToScreen();
        Directory.CreateDirectory(Root);
        if(File.Exists(file)){
            try{store=Decode(File.ReadAllBytes(file));}
            catch{locked=true;store=new Store();}
        }

        foreach(var job in store.jobs)if(job.status=="running"||job.status=="queued"){
            job.status="stopped";job.result="上次程序退出，未自动重新发送。请先核对执行情况。"+(job.engine=="relay"?"\n"+job.result:"");
        }


        Build();
        FormClosing+=(s,e)=>{if(!ending&&(e.CloseReason==CloseReason.UserClosing||e.CloseReason==CloseReason.TaskManagerClosing)){e.Cancel=true;Remember();Hide();log.Clear();IdleCheck();}};
        Shown+=(s,e)=>{SelectThread(desk.thread);
            if(DateTime.UtcNow-desk.accountChecked<TimeSpan.FromMinutes(2)){plan=desk.accountStatus;Sync();}
            else CheckAccount();};
    }
    void IdleCheck(){if(!ending&&!Visible&&active==null&&OnIdle!=null)OnIdle();}
    public bool InUse {get{return active!=null;}}
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int mode);
    public void Reveal(){
        if(!Visible){shown="";Show();}
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        // SW_HIDE in STARTUPINFO can override the first Show call after a quiet launch.
        if(!IsWindowVisible(Handle))ShowWindow(Handle,5);
        Activate();BringToFront();Sync();
    }
    void Toast(string t){if(Visible&&!ending)MessageBox.Show(this,t,"Orbit",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    public static byte[] Encode(Store obj){
        string content=new JavaScriptSerializer{MaxJsonLength=60000000}.Serialize(obj);
        return ProtectedData.Protect(Encoding.UTF8.GetBytes(content),null,DataProtectionScope.CurrentUser);
    }
    public static Store Decode(byte[] bytes){
        return new JavaScriptSerializer{MaxJsonLength=60000000}.Deserialize<Store>(Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser)));
    }
    bool Save(){
        try{
            if(locked)throw new IOException();
            string tmp=file+".new";
            File.WriteAllBytes(tmp,Encode(store));
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            return true;
        }catch{Toast("本地记录无法保存，请检查磁盘或用户权限");return false;}
    }
    string plan="正在核对账号";
    bool checking;
    string Value(string key){string v;return store.values.TryGetValue(key,out v)?v:"";}
    void CheckBalance(){
        decimal amount;
        DateTime dt;
        if(decimal.TryParse(Value("devin"),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out amount)&&amount<=0)
            throw new Problem("手动余额为零，已暂停。请核对官网后更新。");
        if(DateTime.TryParse(Value("expires"),out dt)&&dt.Date<DateTime.Today)
            throw new Problem("记录的活动日期已过，已暂停。请核对官网后更新。");
    }
    async void CheckAccount(){
        if(checking)return;
        checking=true;desk.accountChecked=DateTime.MinValue;Sync();
        try{plan=await Task.Run(()=>Providers.Check());desk.accountStatus=plan;desk.accountChecked=DateTime.UtcNow;}
        catch(Problem e){plan=e.Message;}
        catch{plan="未能核对账号";}
        checking=false;if(!ending)Sync();
    }
    public static void Open(string key){
        string url=key=="usage"?"https://app.devin.ai/settings/usage":key=="link"?"https://app.devin.ai/settings/connections":key=="rules"?"https://docs.devin.ai/admin/billing/chatgpt":Runner.ValidSessionUrl(key)?key:"";
        if(url=="")return;
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{MessageBox.Show("请检查默认浏览器。","Orbit");}
    }
    async void Pump(){
        if(active!=null||ending)return;
        var j=store.jobs.LastOrDefault(x=>x.status=="queued"&&x.engine=="relay"&&!x.gptOnly);if(j==null)return;
        try{CheckBalance();}catch(Problem e){j.status="failed";j.result=e.Message;Save();Sync();Pump();IdleCheck();return;}
        active=new Runner();var r=active;j.status="running";Save();Sync();
        await RunRelay(j,r);
    }
    public bool CanQuit(){return active==null||MessageBox.Show("退出会停止本地执行和排队，云端任务仍可能运行。继续退出？",Text,MessageBoxButtons.YesNo)==DialogResult.Yes;}
    public void Shutdown(){ending=true;if(active!=null)active.Cancel();Dispose();}
}



