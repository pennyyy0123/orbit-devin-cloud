using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;

partial class Hub {
    Form Box(string title,int w,int h){
        var b=new Form{Text=title,AutoScaleMode=AutoScaleMode.None,Font=face,BackColor=White,ForeColor=Ink,ClientSize=new Size(D(w),D(h)),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,ShowIcon=false,StartPosition=FormStartPosition.CenterParent,KeyPreview=true};
        b.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)b.Close();};
        return b;
    }
    Label Note(Form b,string text,int y,int h){
        var l=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Ink,Bounds=new Rectangle(D(22),D(y),b.ClientSize.Width-D(44),D(h)),UseMnemonic=false};
        b.Controls.Add(l);return l;
    }
    Button Do(Form b,string name,int x,int y,Action act,bool main=false){
        var a=new Pill{Text=name,Zoom=scale,Font=face,BackColor=White,ForeColor=main?White:Ink,Fill=main?Blue:Light,Over=main?Rgb(0x2048bf):Rgb(0xeaf0fb),Line=Border,Bounds=R(x,y,140,36)};
        a.Click+=(s,e)=>act();b.Controls.Add(a);return a;
    }
    void StrengthHelp(){
        Toast("标准    用于日常开发、排错和测试。新任务默认使用这一档。\n\n持续推理    可用于长时间调试，单轮最长 24 小时，用量可能更高。\n\n只使用 GPT-6.3 Astra。发送前核对云端实际返回的档位，无法确认时停止发送。");
    }
    void Account(){
        using(var b=Box("Devin 账号",500,224)){
            Note(b,plan,12,58).Font=strong;
            Note(b,"每轮发送前核对 Free 套餐及 ChatGPT 关联。账号关联状态无法证明活动金还有余额，实际抵扣请以官网为准。",70,79);
            Do(b,"检查关联",20,166,()=>Open("link"),true);Do(b,"重新检查",174,166,()=>{b.Close();CheckAccount();});Do(b,"关闭",330,166,b.Close);b.ShowDialog(this);
        }
    }
    void Help(){
        using(var b=Box("计费说明",515,285)){
            Note(b,"$200 是活动金总额，用于标准 Linux 云机器，领取后 30 天或用完即止。GPT 推理使用关联的 ChatGPT 额度。",10,78).Font=strong;
            Note(b,"Orbit 不调用本机 GPT，不自动付费。活动金余额需要在官网核对，左下角手动记录不会自动扣减。\n\n发送时转交本轮文字、仓库名和固定操作限制。不要提交密码或密钥。遇到停止或断线，请核对原会话。",92,116);
            Do(b,"官网用量",22,229,()=>Open("usage"),true);Do(b,"活动规则",184,229,()=>Open("rules"));Do(b,"关闭",350,229,b.Close);b.ShowDialog(this);
        }
    }
    void Balance(){
        using(var b=Box("记录活动金",510,270)){
            Note(b,"核对官网后填写，未知可留空。余额为零或到期日已过时暂停发送。手动记录不会自动扣减。",10,60);
            Note(b,"剩余金额（美元）",76,30);Note(b,"到期日（yyyy-MM-dd）",118,30);
            var amount=new TextBox{Bounds=R(210,78,264,30),Text=Value("devin")};b.Controls.Add(amount);
            var date=new TextBox{Bounds=R(210,120,264,30),Text=Value("expires")};b.Controls.Add(date);
            var error=Note(b,Value("cloudChecked")==""?"":"上次记录  "+Value("cloudChecked"),155,43);
            Do(b,"核对官网用量",20,211,()=>Open("usage"));Do(b,"取消",181,211,b.Close);
            b.AcceptButton=Do(b,"保存记录",343,211,()=>{
                string v=amount.Text.Trim(),d=date.Text.Trim();DateTime dt;
                var inv=System.Globalization.CultureInfo.InvariantCulture;
                if(v!=""&&(!System.Text.RegularExpressions.Regex.IsMatch(v,@"^[0-9]{1,3}(\.[0-9]{1,3})?$")||decimal.Parse(v,inv)>200)){error.Text="余额请填 0 到 200 美元，或留空。";return;}
                if(d!=""&&!DateTime.TryParseExact(d,"yyyy-MM-dd",inv,System.Globalization.DateTimeStyles.None,out dt)){error.Text="请填写 yyyy-MM-dd 格式的日期。";return;}
                var old=store.values;
                store.values=new Dictionary<string,string>(old);
                store.values["devin"]=v;store.values["expires"]=d;store.values["cloudChecked"]=DateTime.Now.ToString("M/d HH:mm");
                if(!Save()){store.values=old;return;}b.Close();Sync();
            },true);
            b.ShowDialog(this);
        }
    }
    void Archive(){
        var list=store.jobs.Where(x=>!Cloud(x)).ToList();
        if(store.legacyDraft!="")list.Insert(0,new Entry{prompt=store.legacyDraft,date="未提交的工作台草稿"});
        Browse("旧版存档 · 只读",list);
    }
    void Earlier(){Browse("本机对话 · 全部记录",store.jobs.Where(x=>Cloud(x)&&x.thread==desk.thread).ToList());}
    void Browse(string caption,List<Entry> entries){
        if(entries.Count==0){Toast("暂无记录。");return;}
        using(var b=Box(caption,680,442)){
            var items=new ComboBox{Bounds=R(20,18,640,32),DropDownStyle=ComboBoxStyle.DropDownList};
            var text=new TalkBox{Bounds=R(22,64,636,300),ForeColor=Ink,Font=face};
            b.Controls.AddRange(new Control[]{items,text});
            foreach(var j in entries)items.Items.Add(j.date+"    "+j.prompt.Substring(0,Math.Min(j.prompt.Length,55)).Replace('\n',' ').Replace('\r',' '));
            var open=Do(b,"打开原会话",20,388,()=>Open(entries[items.SelectedIndex].sessionUrl));
            Do(b,"复制回复",182,388,()=>{try{var j=entries[items.SelectedIndex];Clipboard.SetText(j.result==""?j.prompt:j.result);}catch{MessageBox.Show(b,"剪贴板不可用。");}});
            Do(b,"关闭",520,388,b.Close,true);
            items.SelectedIndexChanged+=(s,e)=>{
                var j=entries[items.SelectedIndex];
                text.Text=TurnLabel(j)+"\n\n"+j.prompt+"\n\n"+j.result;
                open.Visible=Runner.ValidSessionUrl(j.sessionUrl);
            };
            items.SelectedIndex=0;b.ShowDialog(this);
        }
    }
    async void Sessions(){
        cloud.Enabled=false;
        try{
            var rows=await Task.Run(()=>Runner.CloudSessions(15));
            if(ending||!Visible)return;
            if(rows.Count==0){Toast("暂无云端会话。");return;}
            using(var b=Box("最近的云端会话",670,425)){
                var list=new ListBox{Bounds=R(20,18,630,327),IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,Font=face};
                foreach(var c in rows)list.Items.Add(c.created+"    "+c.status+"    "+c.title);
                b.Controls.Add(list);list.SelectedIndex=0;
                Action open=()=>{if(list.SelectedIndex>=0)Open(rows[list.SelectedIndex].url);};
                list.DoubleClick+=(s,e)=>open();Do(b,"打开原会话",20,366,open,true);Do(b,"关闭",507,366,b.Close);
                b.ShowDialog(this);
            }
        }catch(Problem p){Toast(p.Message);}catch{Toast("无法读取云端会话，请检查网络。");}
        finally{if(!ending)cloud.Enabled=true;}
    }
}


