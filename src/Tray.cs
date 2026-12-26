using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Runtime.InteropServices;

class Tray:ApplicationContext {
    Hub hub;
    readonly System.Windows.Forms.Timer release=new System.Windows.Forms.Timer{Interval=15000};
    readonly DeskState desk=new DeskState();
    void ShowDesk(){
        release.Stop();
        if(hub==null||hub.IsDisposed){
            var next=new Hub(icon,desk);
            next.OnIdle=()=>{if(hub==next&&!next.Visible&&!next.InUse)release.Start();};
            hub=next;
        }
        hub.Reveal();
    }
    readonly NotifyIcon icon=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly RegisteredWaitHandle registration;
    readonly Control dispatch=new Control();
    readonly EventWaitHandle wake;
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){
        bool first;
        using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\OrbitDesk_20261226",out first)){
            if(!first){ev.Set();return;}
            System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)3072;
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var app=new Tray(ev,args.Contains("--quiet")))Application.Run(app);
        }
    }
    Tray(EventWaitHandle ev,bool quiet){
        wake=ev;
        release.Tick+=(s,e)=>{
            release.Stop();
            if(hub==null||hub.Visible||hub.InUse)return;
            var old=hub;hub=null;old.Shutdown();
        };
        dispatch.CreateControl();

        icon.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        icon.Text="Orbit · Devin Cloud";
        icon.ContextMenuStrip=menu;
        icon.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ShowDesk();};
        icon.BalloonTipClicked+=(s,e)=>ShowDesk();
        icon.Visible=true;
        menu.Items.Add(Item("打开 Devin Cloud 工作台",ShowDesk));
        menu.Items.Add(Item("核对活动用量",()=>Hub.Open("usage")));
        bool auto=false;
        try{using(var key=Registry.CurrentUser.OpenSubKey(runKey))auto=key!=null&&key.GetValue("AIQuotaTray")!=null;}catch{}
        var startup=Item("登录 Windows 时启动",()=>{},auto);
        startup.Click+=(s,e)=>{
            try{using(var key=Registry.CurrentUser.CreateSubKey(runKey)){
                if(startup.Checked)key.DeleteValue("AIQuotaTray",false);
                else key.SetValue("AIQuotaTray","\""+Application.ExecutablePath+"\" --quiet");
                startup.Checked=!startup.Checked;
            }}catch{MessageBox.Show("无法调整启动项。","Orbit");}
        };
        menu.Items.Add(startup);
        menu.Items.Add(Item("退出 Orbit",()=>{if(hub==null||hub.CanQuit())ExitThread();}));
        registration=ThreadPool.RegisterWaitForSingleObject(wake,(s,t)=>{
            try{dispatch.BeginInvoke(new Action(ShowDesk));}catch(InvalidOperationException){}
        },null,-1,false);
        if(!quiet)ShowDesk();
    }
    static ToolStripMenuItem Item(string name,Action act,bool check=false){
        var m=new ToolStripMenuItem(name){Checked=check};m.Click+=(s,e)=>act();return m;
    }
    protected override void ExitThreadCore(){
        registration.Unregister(null);release.Stop();release.Dispose();dispatch.Dispose();
        icon.Visible=false;var image=icon.Icon;icon.Dispose();if(image!=null)image.Dispose();if(hub!=null)hub.Shutdown();menu.Dispose();base.ExitThreadCore();
    }
}



