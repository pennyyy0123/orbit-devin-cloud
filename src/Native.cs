using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

sealed class DeskState {
    public class Draft {public string text,repo;public int mode;}
    public readonly Dictionary<string,Draft> drafts=new Dictionary<string,Draft>();
    public string thread="",accountStatus="";
    public DateTime accountChecked=DateTime.MinValue;
}
sealed class Pill:Button {
    public Color Fill,Over,Line;
    public string Glyph="";
    public Font IconFont;
    public float Zoom;
    bool hover;
    public Pill(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(BackColor);
        var color=Enabled?ForeColor:Color.FromArgb(137,153,179);
        Hub.Round(g,new Rectangle(1,1,Width-2,Height-2),(int)(Zoom*9),Enabled?(hover?Over:Fill):Color.FromArgb(235,240,248),Focused?Color.CornflowerBlue:Line);
        var fmt=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter;
        int offset=0;
        if(Glyph!=""){
            var w=TextRenderer.MeasureText(g,Text,Font,new Size(999,Height),fmt).Width;
            offset=(int)(22*Zoom);
            TextRenderer.DrawText(g,Glyph,IconFont,new Rectangle((Width-w-offset)/2,0,(int)(16*Zoom),Height),color,fmt);
        }
        TextRenderer.DrawText(g,Text,Font,new Rectangle(offset,0,Width-offset,Height),color,fmt|TextFormatFlags.EndEllipsis);
    }
}
sealed class PromptBox:TextBox {
    public bool Composing;
    protected override void WndProc(ref Message m){
        if(m.Msg==0x10d)Composing=true;
        if(m.Msg==0x10e||m.Msg==8)Composing=false;
        base.WndProc(ref m);
        if(m.Msg==15&&TextLength==0&&!Composing){
            using(var g=Graphics.FromHwnd(Handle)){
                var r=ClientRectangle;r.X+=3;
                TextRenderer.DrawText(g,"直接告诉 Devin 要做什么…",Font,r,Color.FromArgb(133,148,174),TextFormatFlags.Top|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix);
            }
        }
    }
}
sealed class TalkBox:RichTextBox {
    public TalkBox(){ReadOnly=true;BorderStyle=BorderStyle.None;DetectUrls=false;BackColor=Color.White;ScrollBars=RichTextBoxScrollBars.Vertical;HideSelection=false;MaxLength=0;}
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        SendMessage(Handle,0x452,IntPtr.Zero,IntPtr.Zero); // EM_SETUNDOLIMIT for the read-only transcript
    }
    public void Freeze(bool frozen){
        SendMessage(Handle,11,frozen?IntPtr.Zero:(IntPtr)1,IntPtr.Zero);
        if(!frozen)Invalidate();
    }
    public void End(){Select(TextLength,0);ScrollToCaret();}
}
partial class Hub {
    float scale;
    const string Standard=DevinBridge.Standard,Long=DevinBridge.Persistent;
    static readonly Color Navy=Rgb(0x12223e),N2=Rgb(0x1e3457),Ink=Rgb(0x192c49),Muted=Rgb(0x627794),Blue=Rgb(0x2e5ad9),Light=Rgb(0xf4f7fc),Border=Rgb(0xdce5f3),LightText=Rgb(0xc1d2ea),White=Color.White;
    static Color Rgb(int color){return Color.FromArgb(color>>16,(color>>8)&255,color&255);}
    static bool Cloud(Entry j){return j.engine=="relay"&&!j.gptOnly;}
    static bool Busy(Entry j){return j!=null&&(j.status=="running"||j.status=="queued");}
    Entry Current(){return store.jobs.FirstOrDefault(j=>Cloud(j)&&j.thread==desk.thread);}
    static string Phase(Entry j){
        if(j==null)return "直连 Devin Cloud";
        switch(j.status=="running"?j.phase:j.status){
        case "queued":return "等待执行";case "checking":return "核对 Free 套餐和 ChatGPT 关联…";
        case "selecting":return "核对云端 GPT 档位…";case "dispatch":return "Devin 正在执行…";
        case "failed":return "请检查任务";case "stopped":return "本地已停止";case "done":return "Devin 已回复";
        case "clarify":return "旧版追问";default:return "正在连接云端…";}
    }
    readonly List<Font> fonts=new List<Font>();
    Font face,small,strong,hero,heading,icons,cloudFont,wordmark,body;
    Font F(float size,bool bold=false,string family="Microsoft YaHei UI"){
        var f=new Font(family,size*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        fonts.Add(f);return f;
    }
    int D(float x){return (int)Math.Round(scale*x);}
    Rectangle R(int x,int y,int w,int h){return new Rectangle(D(x),D(y),D(w),D(h));}
    internal static void Round(Graphics g,Rectangle r,int radius,Color fill,Color line){
        int d=Math.Min(2*radius,Math.Min(r.Width,r.Height));if(d<1)return;
        using(var p=new GraphicsPath()){
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var b=new SolidBrush(fill))g.FillPath(b,p);
            if(!line.IsEmpty)using(var pen=new Pen(line))g.DrawPath(pen,p);
        }
    }
    void T(Graphics g,string s,Font f,Color c,int x,int y,int w,int h,bool center=false){
        if(w>0)TextRenderer.DrawText(g,s??"",f,R(x,y,w,h),c,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|(center?TextFormatFlags.HorizontalCenter:0));
    }
    Pill Btn(string text,Action action,string glyph="",int style=0){
        var b=new Pill{Text=text,Glyph=glyph,IconFont=icons,Zoom=scale,Font=style==1?strong:face,BackColor=White,Fill=White,Over=Rgb(0xeaf1ff),Line=Border,ForeColor=Ink};
        if(style==1){b.Fill=Blue;b.ForeColor=White;b.Over=Rgb(0x214abe);b.Line=Color.Empty;}
        if(style==2){b.Fill=b.BackColor=Navy;b.ForeColor=LightText;b.Line=Color.Empty;b.Over=N2;}
        if(style==3){b.ForeColor=Blue;b.Line=Color.Empty;b.Font=small;}
        b.Click+=(s,e)=>{try{action();}catch(Problem ex){Toast(ex.Message);}catch(Exception){Toast("操作未完成，请检查本机状态。");}};
        Controls.Add(b);return b;
    }
    TextBox input,repo;
    ComboBox mode;
    ListBox history;
    TalkBox log;
    Pill fresh,cloud,archive,edit,usage,account,help,original,drop,send,stop,copy,refill,guide,rules,older;
    readonly List<Pill> quick=new List<Pill>();
    bool building=true,switching;
    int W,H,L,X,A,Y,B,C,mid;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string value);
    void Build(){
        SuspendLayout();DoubleBuffered=true;ResizeRedraw=true;BackColor=Light;
        face=F(13);small=F(12);strong=F(13,true);hero=F(24,true);heading=F(19,true);
        wordmark=F(25,true,"Segoe UI");icons=F(15,false,"Segoe MDL2 Assets");cloudFont=F(34,false,"Segoe MDL2 Assets");body=F(15);
        Font=face;
        fresh=Btn("新建云任务",()=>Switch(""),"\uE710",1);fresh.BackColor=Navy;
        cloud=Btn("云端会话",Sessions,"\uE753",2);archive=Btn("旧版存档",Archive,"\uE7B8",2);
        edit=Btn("记录",Balance,"",2);edit.BackColor=edit.Fill=N2;edit.Font=small;
        usage=Btn("核对官网用量",()=>Open("usage"),"\uE8A7",2);usage.BackColor=N2;usage.Fill=Rgb(0x294779);usage.Over=Rgb(0x36578a);
        account=Btn("正在核对账号",Account,"\uE77B",3);account.BackColor=account.Fill=Light;account.ForeColor=Ink;
        help=Btn("计费说明",Help,"\uE897");help.BackColor=Light;
        original=Btn("打开原会话",()=>Open(Current().sessionUrl),"\uE8A7",3);
        drop=Btn("删除",RemoveThread,"\uE74D",3);drop.ForeColor=Muted;
        copy=Btn("复制回复",()=>{Clipboard.SetText(Current().result);copy.Text="已复制";},"",3);
        refill=Btn("填回输入框",()=>{input.Text=Current().prompt+input.Text;input.Focus();},"",3);
        older=Btn("更早记录",Earlier,"",3);
        stop=Btn("请求停止",Stop,"",3);stop.ForeColor=Rgb(0xb64a39);
        guide=Btn("?",StrengthHelp,"",3);guide.AccessibleName="推理强度说明";
        rules=Btn("活动规则",()=>Open("rules"),"\uE8A7",3);
        input=new PromptBox{BorderStyle=BorderStyle.None,Multiline=true,MaxLength=12000,Font=body,ForeColor=Ink,AcceptsReturn=true,ScrollBars=ScrollBars.None,AccessibleName="Devin 云端任务"};
        input.KeyDown+=(s,e)=>{if(e.KeyCode!=Keys.Enter||e.Shift||((PromptBox)input).Composing)return;e.SuppressKeyPress=true;if(send.Enabled)Submit();};
        input.GotFocus+=(s,e)=>Invalidate();input.LostFocus+=(s,e)=>Invalidate();input.TextChanged+=(s,e)=>{if(input.TextLength==0)input.Invalidate();};
        repo=new TextBox{BorderStyle=BorderStyle.None,MaxLength=230,Font=face,ForeColor=Ink,BackColor=Light,AccessibleName="可选 GitHub 仓库"};
        mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=strong,ForeColor=Blue,FlatStyle=FlatStyle.Flat,BackColor=Rgb(0xeef4ff),AccessibleName="GPT 推理强度"};
        mode.Items.AddRange(new string[]{"标准","持续推理"});mode.SelectedIndex=0;mode.SelectedIndexChanged+=(s,e)=>Invalidate();
        history=new ListBox{BorderStyle=BorderStyle.None,IntegralHeight=false,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=D(38),BackColor=Navy,ForeColor=White,Font=face,AccessibleName="本机对话"};
        history.DrawItem+=DrawThread;
        history.SelectedIndexChanged+=(s,e)=>{if(!switching&&history.SelectedItem!=null)Switch(((Entry)history.SelectedItem).thread);};
        log=new TalkBox{Font=body,ForeColor=Ink,AccessibleName="对话记录"};
        Controls.AddRange(new Control[]{input,repo,mode,history,log});
        SendMessage(repo.Handle,0x1501,(IntPtr)1,"可选仓库 · owner/repo");
        send=Btn("发送至云端",Submit,"\uE724",1);
        Template("开发工具","\uE943","帮我开发一个小工具，提供可运行的源码、启动方法和测试结果。具体需求是：\r\n");
        Template("运行测试","\uE73E","请检查指定仓库，在云端运行已有测试，定位失败原因，给出复现步骤和最小修复建议。先不要修改代码。");
        Template("数据分析","\uE9D2","请分析以下数据，给出可复现的处理脚本、统计图和结论，并说明数据限制。\r\n");
        ActiveControl=input;building=false;
        Resize+=(s,e)=>Arrange();Arrange();ResumeLayout(false);
    }
    void Template(string title,string glyph,string text){
        quick.Add(Btn(title,()=>{input.Text=text+input.Text;input.SelectionStart=input.TextLength;input.Focus();},glyph));
    }
    void Place(Control c,int x,int y,int w,int h){c.Bounds=R(x,y,w,h);}
    void Arrange(){
        if(building||ending||WindowState==FormWindowState.Minimized)return;
        W=(int)(ClientSize.Width/scale);H=(int)(ClientSize.Height/scale);
        bool slim=W<990,compact=H<650;
        L=slim?183:226;int pad=slim?14:26;X=L+pad;A=W-pad-X;Y=compact?58:74;B=H-(compact?12:22);
        C=B-(compact?190:220);mid=X+A/2;
        int ix=X+(slim?16:30),iw=2*(mid-ix),edge=ix+iw;
        SuspendLayout();
        Place(fresh,15,compact?60:77,L-30,42);Place(cloud,15,compact?107:125,L-30,38);
        int sy=compact?176:205;
        Place(history,14,sy,L-28,Math.Max(48,H-218-sy));
        Place(archive,15,H-212,L-30,38);Place(edit,L-70,H-155,46,27);Place(usage,26,H-63,L-52,34);
        Place(account,W-pad-305, (Y-36)/2,190,36);Place(help,W-pad-109,(Y-36)/2,109,36);
        Place(original,X+A-202,Y+9,116,32);Place(drop,X+A-85,Y+9,72,32);
        Place(older,X+12,Y+55,86,27);
        Place(log,ix,Y+(hasOlder?86:61),iw,C-Y-(hasOlder?120:95));
        int qy=Y+52+(C-Y-88)/2+(compact?39:54);
        for(int k=0;k<3;k++)Place(quick[k],mid-174+k*120,qy,108,compact?32:37);
        Place(copy,edge-87,C-31,87,28);Place(stop,edge-96,C-31,96,28);
        Place(refill,edge-179,C-31,90,28);
        Place(input,ix+16,C+13,iw-29,compact?40:64);
        Place(repo,ix+23,B-120,slim?155:190,26);
        Place(send,edge-145,B-132,130,40);
        Place(mode,ix+185,B-72,105,26);Place(guide,ix+294,B-74,25,26);
        Place(rules,mid+121,B-32,91,26);
        ResumeLayout(false);Invalidate();
    }

    string topic="新任务";
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(building||ending||WindowState==FormWindowState.Minimized)return;
        var g=e.Graphics;bool slim=W<990,compact=H<650;
        int ix=X+(slim?16:30),iw=2*(mid-ix);
        using(var b=new SolidBrush(Navy))g.FillRectangle(b,0,0,D(L),ClientSize.Height);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int cy=compact?31:39;
        using(var p=new Pen(Rgb(0x6395ff),D(5))){
            for(int i=0;i<3;i++){p.Color=i==0?Rgb(0x699eff):i==1?Rgb(0x49d9bf):Rgb(0xb39bff);g.DrawArc(p,R(23,cy-13,26,26),-84+i*120,108);}
        }
        T(g,"Orbit",wordmark,White,61,cy-22,L-66,44);
        T(g,"本机对话",small,LightText,24,compact?148:172,L-40,26);
        if(history.Items.Count==0)T(g,"发送后在这里续聊",small,Rgb(0x8ea7cc),23,compact?181:211,L-38,26);
        Round(g,R(15,H-165,L-30,149),12,N2,Rgb(0x2d4569));
        T(g,"$200 活动金",strong,White,27,H-156,L-95,29);
        string money=Value("devin"),expiry=Value("expires");
        T(g,money==""?"余额待核对":"$"+money+"  手动余额",face,White,27,H-123,L-49,25);
        T(g,expiry==""?"到期日未记录":"到期 "+expiry,small,LightText,27,H-97,L-48,25);
        T(g,"Devin Cloud",heading,Ink,X,0,150,Y);
        if(!slim){
            Round(g,R(X+149,(Y-27)/2,77,27),8,Rgb(0xe2f4ef),Color.Empty);
            T(g,"直连云端",small,Rgb(0x16786c),X+149,0,77,Y,true);
        }
        Round(g,R(X,Y,A,B-Y),16,White,Border);
        T(g,topic,strong,Ink,X+21,Y,A-238,51);
        using(var pen=new Pen(Border)){
            g.DrawLine(pen,D(X),D(Y+51),D(X+A),D(Y+51));
            Round(g,R(ix,C,iw,B-C-36),15,White,input.Focused?Rgb(0x6f96f1):Rgb(0xc4d3eb));
            g.DrawLine(pen,D(ix+16),D(B-84),D(ix+iw-16),D(B-84));
        }
        if(desk.thread==""){
            int ym=Y+52+(C-Y-88)/2;
            if(!compact){
                Round(g,R(mid-30,ym-100,60,56),17,Rgb(0xebf3ff),Color.Empty);
                T(g,"\uE753",cloudFont,Blue,mid-30,ym-100,60,56,true);
            }
            T(g,"交给 Devin 在云端完成",compact?heading:hero,Ink,X+12,ym-42,A-24,41,true);
            T(g,"直接使用云端 GPT，发送前核对推理强度。",face,Muted,X+10,ym+1,A-20,25,true);
            if(!compact)T(g,"支持已授权的 GitHub 仓库，本机目录不会自动上传。",face,Muted,X+10,ym+23,A-20,24,true);
        }
        T(g,locked?"本机记录不可写，请检查存储":Phase(Current()),small,Muted,ix+3,C-33,iw-192,31);
        Round(g,R(ix+15,B-128,slim?172:207,32),7,Light,Border);
        if(!slim)T(g,"Enter 发送   ·   Shift + Enter 换行",small,Muted,ix+230,B-130,iw-380,36);
        T(g,"GPT-6.3 Astra",strong,Ink,ix+17,B-81,103,42);
        T(g,"推理强度",small,Muted,ix+127,B-81,57,42);
        string note=mode.SelectedIndex==1?(slim?"最长 24 小时":"最长 24 小时，用量可能更高"):"适合日常开发与调试";
        if(iw>=430||mode.SelectedIndex==1)T(g,note,small,mode.SelectedIndex==1?Rgb(0xb6681c):Muted,ix+325,B-81,iw-335,42);
        T(g,"活动金抵扣云机器用量，GPT 推理仍用 ChatGPT 额度。",small,Muted,mid-205,B-37,333,36,true);
    }
    void DrawThread(object s,DrawItemEventArgs e){
        if(e.Index<0||e.Index>=history.Items.Count)return;
        var j=(Entry)history.Items[e.Index];var r=e.Bounds;
        using(var b=new SolidBrush(Navy))e.Graphics.FillRectangle(b,r);
        r.Inflate(-1,-D(2));
        if((e.State&DrawItemState.Selected)!=0)Round(e.Graphics,r,D(8),Rgb(0x243f6c),Color.Empty);
        r.Inflate(-D(9),0);
        TextRenderer.DrawText(e.Graphics,Busy(j)?"●":"\uE8BD",Busy(j)?face:icons,r,Busy(j)?Rgb(0x49d9bf):LightText,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
        r.X+=D(24);r.Width-=D(24);
        TextRenderer.DrawText(e.Graphics,TitleOf(j),face,r,White,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
    string TitleOf(Entry j){
        var first=store.jobs.LastOrDefault(t=>Cloud(t)&&t.thread==j.thread)??j;
        return first.prompt.Substring(0,Math.Min(80,first.prompt.Length)).Replace('\r',' ').Replace('\n',' ');
    }
    void Remember(){
        var saved=new DeskState.Draft{text=input.Text,repo=repo.Text,mode=mode.SelectedIndex};
        if(saved.text==""&&((desk.thread==""&&saved.repo==""&&saved.mode==0)||(desk.thread!=""&&saved.mode==(Current()!=null&&Current().model==Long?1:0))))desk.drafts.Remove(desk.thread);
        else desk.drafts[desk.thread]=saved;
    }
    void Switch(string thread){if(thread==desk.thread){input.Focus();return;}Remember();SelectThread(thread);}
    void SelectThread(string thread){
        desk.thread=thread;
        var j=Current();
        if(j==null)desk.thread="";
        DeskState.Draft d;desk.drafts.TryGetValue(desk.thread,out d);
        input.Text=d==null?"":d.text;
        repo.Text=j!=null?j.repo:d==null?"":d.repo;
        mode.SelectedIndex=d!=null?d.mode:j!=null&&j.model==Long?1:0;
        shown="";copy.Text="复制回复";Sync();input.Focus();input.SelectionStart=input.TextLength;
    }
    void Submit(){
        if(Busy(Current())||locked)return;
        var name=Regex.Replace(repo.Text.Trim(),@"^https://github\.com/","",RegexOptions.IgnoreCase).TrimEnd('/');
        name=Regex.Replace(name,@"\.git$","",RegexOptions.IgnoreCase);
        try{Ask(input.Text,desk.thread,name,mode.SelectedIndex==1?Long:Standard);}
        catch(Problem p){Toast(p.Message);}catch{Toast("无法提交，请检查本机存储与任务状态。");}
    }
    void Stop(){
        var j=Current();if(!Busy(j))return;
        if(j.status=="queued"){j.status=j.phase="stopped";j.result="已取消排队。";Save();Sync();}
        else if(active!=null){active.Cancel();stop.Text="正在停止";stop.Enabled=false;}
    }
    void RemoveThread(){
        string id=desk.thread;if(id==""||Busy(Current()))return;
        if(MessageBox.Show(this,"删除本机上的整组对话？云端记录会保留。","Orbit",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        var old=store.jobs;
        store.jobs=old.Where(j=>!Cloud(j)||j.thread!=id).ToList();
        if(!Save()){store.jobs=old;return;}
        desk.drafts.Remove(id);SelectThread("");
    }
    string shown="";
    bool hasOlder;
    int lastLength;
    void Sync(){
        if(ending||!Visible||building)return;
        var j=Current();bool busy=Busy(j),empty=j==null;
        topic=empty?"新任务":TitleOf(j);
        switching=true;history.BeginUpdate();
        try{
            var items=store.jobs.Where(Cloud).GroupBy(t=>t.thread).Select(g=>g.First()).ToArray();
            if(!items.SequenceEqual(history.Items.Cast<Entry>())){history.Items.Clear();history.Items.AddRange(items);}
            history.SelectedIndex=Array.IndexOf(items,j);
        }finally{history.EndUpdate();switching=false;}
        history.Visible=history.Items.Count>0;
        account.Text=checking?"正在核对账号":plan.StartsWith("Free")?plan:"查看账号状态";
        original.Visible=!empty&&Runner.ValidSessionUrl(j.sessionUrl);
        drop.Visible=!empty&&!busy;send.Enabled=!busy&&!locked;
        send.Text=busy?"执行中":empty?"发送至云端":"继续发送";
        repo.ReadOnly=!empty;mode.Enabled=!busy;
        stop.Visible=busy;stop.Enabled=true;stop.Text=busy&&j.status=="queued"?"取消排队":"请求停止";
        copy.Visible=!empty&&!busy&&j.result!="";
        refill.Visible=!empty&&(j.status=="failed"||j.status=="stopped");
        foreach(var btn in quick)btn.Visible=empty;
        log.Visible=!empty;
        var next=empty?"new":j.id+j.status+j.phase;
        if(next!=shown){
            shown=next;
            if(empty){log.Clear();hasOlder=false;}
            else Render(j);
            older.Visible=hasOlder;Arrange();
        }
        Invalidate();
    }
    void Append(string text,Font font,Color ink){
        log.Select(log.TextLength,0);log.SelectionColor=ink;log.SelectionFont=font;log.AppendText(text);
    }
    static string TurnLabel(Entry t){
        return t.date+(DevinBridge.Supported(t.model)?"   ·   GPT-6.3 Astra   ·   "+(t.model==Long?"持续推理":"标准")+(t.confirmedModel==t.model?"   ·   云端已确认":"   ·   未确认"):"");
    }
    void Render(Entry j){
        var thread=store.jobs.Where(t=>Cloud(t)&&t.thread==j.thread);
        var recent=new List<Entry>();int length=0;
        foreach(var t in thread){
            length+=t.result.Length+t.prompt.Length;
            if(recent.Count==8||(recent.Count>0&&length>120000))break;
            recent.Add(t);
        }
        hasOlder=thread.Skip(recent.Count).Any();recent.Reverse();
        log.Freeze(true);
        try{
            log.Clear();
            foreach(var t in recent){
                Append("你    "+TurnLabel(t)+"\n",strong,Blue);
                Append(t.prompt+"\n\n",body,Ink);
                Append((t.status=="clarify"?"旧版 GPT":Busy(t)?Phase(t):"Devin Cloud   ·   "+Phase(t))+"\n",strong,Muted);
                Append(t.result,body,Ink);
                if(t!=j)Append("\n\n",body,Ink);
            }
            lastLength=j.result.Length;log.End();
        }finally{log.Freeze(false);}
    }
    void Stream(Entry j){
        if(j.result.Length<=lastLength){Render(j);return;}
        int pos=log.SelectionStart,len=log.SelectionLength;
        bool follow=len==0&&log.GetPositionFromCharIndex(Math.Max(0,log.TextLength-1)).Y<log.Height;
        Append(j.result.Substring(lastLength),body,Ink);lastLength=j.result.Length;
        if(follow)log.End();else log.Select(pos,len);
    }
    protected override void Dispose(bool disposing){
        var oldIcon=disposing&&!IsDisposed?Icon:null;
        base.Dispose(disposing);
        if(oldIcon!=null)oldIcon.Dispose();
        if(disposing){foreach(var f in fonts)f.Dispose();fonts.Clear();}
    }
}



