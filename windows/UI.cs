using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using System.IO;

namespace Oral {
static class Design {
    public static readonly Color Teal=Color.FromArgb(14,112,101), Ink=Color.FromArgb(23,45,55), Pale=Color.FromArgb(236,243,242);
    public static Font Font(float size=10,FontStyle style=FontStyle.Regular){return new Font("Segoe UI",size,style);}
    public static Label Label(Control p,string s,int x,int y,int w,int h,float size=10,bool bold=false){
        var l=new Label {Text=s,UseMnemonic=false,Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,Font=Font(size,bold?FontStyle.Bold:FontStyle.Regular)};
        p.Controls.Add(l);return l;
    }
    public static Button Button(Control p,string s,int x,int y,int w,int h,Action click,bool primary=false){
        var b=new Button {Text=s,Bounds=new Rectangle(x,y,w,h),FlatStyle=FlatStyle.Flat,BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Ink,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=primary?Teal:Color.FromArgb(198,214,213);b.Click+=(o,e)=>click();p.Controls.Add(b);return b;
    }
    public static void Init(Form f,string title,int w,int h){
        f.AutoScaleDimensions=new SizeF(96,96);f.AutoScaleMode=AutoScaleMode.Dpi;f.Font=Font();f.ForeColor=Ink;f.BackColor=Pale;
        f.Text=title;f.StartPosition=FormStartPosition.CenterScreen;f.ClientSize=new Size(w,h);
        f.FormBorderStyle=FormBorderStyle.FixedSingle;f.MaximizeBox=false;f.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    }
}
internal sealed class PanelForm:Form {
    Label state,phrase,body; Panel viewport;
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr a,IntPtr b);
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams {get{var c=base.CreateParams;c.ExStyle|=0x08000080;return c;}}
    protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=(IntPtr)3;return;}base.WndProc(ref m);}
    public PanelForm(){
        Design.Init(this,"Ответ",580,273);FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;BackColor=Color.FromArgb(23,38,46);ForeColor=Color.White;Opacity=.97;
        state=Design.Label(this,"",18,6,510,30,11,true);state.ForeColor=Color.Aquamarine;
        var x=Design.Label(this,"×",538,3,38,34,17);x.Cursor=Cursors.Hand;x.Click+=(a,b)=>Hide();
        phrase=Design.Label(this,"",18,36,542,42,10);phrase.ForeColor=Color.LightGray;phrase.AutoEllipsis=true;
        viewport=new Panel{Bounds=new Rectangle(16,82,550,179),AutoScroll=true};Controls.Add(viewport);
        body=Design.Label(viewport,"",0,0,526,170,17);body.AutoSize=true;body.MaximumSize=new Size(522,0);
        foreach(Control c in new Control[]{this,state,phrase,body,viewport})c.MouseDown+=(a,e)=>{if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}};
    }
    protected override void OnLoad(EventArgs e){base.OnLoad(e);var a=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(a.Left+(a.Width-Width)/2,a.Top+Math.Max(0,(a.Height-Height)/2-a.Height/12));}
    public void Render(string status,string heard,string answer,int size){
        state.Text=status;phrase.Text=heard;
        if(Math.Abs(body.Font.Size-size)>.1){var old=body.Font;body.Font=Design.Font(size);old.Dispose();}
        if(body.Text!=answer){body.Text=answer;viewport.AutoScrollPosition=Point.Empty;}
    }
}
internal sealed class MainForm:Form {
    const string RegistryPath=@"Software\OralHelper";
    const string Aliases="Михайло, Михайле, Миша, Міша, Дідик, Дидик";
    [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    sealed class Source {
        public int Id;public string Name;
        public override string ToString(){return Name+"   ·   "+Id;}
    }
    sealed class Clip {public short[] Data;public long End;public bool Split;}
    readonly PanelForm panel=new PanelForm();
    readonly ProgressBar meter=new ProgressBar();
    readonly ComboBox sources=new ComboBox(),languages=new ComboBox();
    readonly CheckBox course=new CheckBox(),auto=new CheckBox();
    readonly TextBox input=new TextBox(),names=new TextBox(),output=new TextBox();
    readonly NumericUpDown size=new NumericUpDown();
    readonly Label heard,status,hot;
    readonly Button start;
    Conversation memory=new Conversation();CancellationTokenSource session,reply;
    string phase="Готов к работе",message="",source="",query="",busy="",lang="auto";
    int level,queued;bool manualNext,hotkey;volatile bool inSpeech;
    DateTime manualTime;string manual="";
    public MainForm(){
        Design.Init(this,"Устный помощник",644,615);
        Design.Label(this,"Устный помощник",23,12,412,41,18,true);
        Design.Label(this,"Whisper small   ·   Qwen 3   ·   на этом компьютере",25,54,453,24).ForeColor=Design.Teal;
        Design.Button(this,"Панель",491,22,128,39,()=>ShowPanel());
        course.Text="Захист України · українською";course.SetBounds(27,91,275,27);
        auto.Text="Автоответ по имени";auto.SetBounds(322,91,280,27);Controls.AddRange(new Control[]{course,auto});
        sources.DropDownStyle=ComboBoxStyle.DropDownList;sources.SetBounds(27,134,277,35);Controls.Add(sources);
        Design.Button(this,"↻",311,132,44,32,RefreshList);
        languages.DropDownStyle=ComboBoxStyle.DropDownList;languages.Items.AddRange(new object[]{"Авто UA/RU","Українська","Русский"});languages.SetBounds(365,134,131,30);
        languages.SelectedIndexChanged+=(s,e)=>lang=new[]{"auto","uk","ru"}[languages.SelectedIndex];Controls.Add(languages);
        start=Design.Button(this,"Начать",506,130,113,36,Toggle,true);
        status=Design.Label(this,"",26,177,463,30,10,true);status.ForeColor=Design.Teal;meter.SetBounds(498,186,121,11);Controls.Add(meter);
        heard=Design.Label(this,"",26,210,592,48,11);heard.AutoEllipsis=true;
        Design.Button(this,"Ответить на последний вопрос",26,264,276,35,Last);hot=Design.Label(this,"Ctrl + Alt + J",315,264,295,35);
        input.SetBounds(26,317,465,32);input.Font=Design.Font(12);input.AccessibleName="Вопрос вручную";Controls.Add(input);
        input.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Manual();}};
        Design.Button(this,"Ответить",506,313,113,36,Manual,true);
        output.SetBounds(26,363,593,102);output.Multiline=true;output.ReadOnly=true;output.BackColor=Color.White;output.ScrollBars=ScrollBars.Vertical;output.Font=Design.Font(11);output.AccessibleName="Ответ";Controls.Add(output);
        Design.Label(this,"Мои имена через запятую",26,478,428,24,10,true);
        Design.Label(this,"Шрифт",515,478,100,24,10,true);
        names.SetBounds(26,507,469,31);Controls.Add(names);size.SetBounds(514,507,105,30);size.Minimum=12;size.Maximum=34;Controls.Add(size);
        using(var k=Registry.CurrentUser.CreateSubKey(RegistryPath)){
            names.Text=(string)k.GetValue("names",Aliases);size.Value=Math.Max(12,Math.Min(34,(int)k.GetValue("size",17)));
            course.Checked=(int)k.GetValue("course",1)!=0;auto.Checked=(int)k.GetValue("auto",1)!=0;
            languages.SelectedIndex=Math.Max(0,Math.Min(2,(int)k.GetValue("lang",0)));
        }
        Design.Label(this,"Выберите запущенный Zoom или введите вопрос вручную.\nЗвук и реплики обрабатываются в памяти. Камера и микрофон не нужны.",26,548,595,54,9);
        size.ValueChanged+=(s,e)=>Render();
        Shown+=(s,e)=>{hotkey=RegisterHotKey(Handle,527,0x4003,0x4A);if(!hotkey)hot.Text="Ctrl + Alt + J занята";RefreshList();Render();};
        FormClosing+=(s,e)=>{
            Stop();if(hotkey)UnregisterHotKey(Handle,527);panel.Dispose();
            using(var k=Registry.CurrentUser.CreateSubKey(RegistryPath)){
                k.SetValue("names",names.Text);k.SetValue("size",(int)size.Value);k.SetValue("course",course.Checked?1:0);
                k.SetValue("auto",auto.Checked?1:0);k.SetValue("lang",languages.SelectedIndex);
            }
        };
    }
    protected override void WndProc(ref Message m){if(m.Msg==0x312 && (int)m.WParam==527){Last();return;}base.WndProc(ref m);}
    void RefreshList(){
        if(session!=null)return;
        int old=(sources.SelectedItem as Source)?.Id??0;
        var choices=Process.GetProcesses().Select(p=>{
            using(p){try{var name=p.ProcessName;
                if(p.Id==Process.GetCurrentProcess().Id || (p.MainWindowHandle==IntPtr.Zero&&!name.Equals("Zoom",StringComparison.OrdinalIgnoreCase)))return null;
                return new Source{Id=p.Id,Name=name};}catch{return null;}}
        }).Where(x=>x!=null).OrderByDescending(x=>x.Name.Equals("Zoom",StringComparison.OrdinalIgnoreCase)).ThenBy(x=>x.Name).ToList();
        sources.DataSource=choices;
        int at=choices.FindIndex(x=>x.Id==old);
        sources.SelectedIndex=at>=0?at:choices.FindIndex(x=>x.Name.Equals("Zoom",StringComparison.OrdinalIgnoreCase));
    }
    void ShowPanel(){Render();if(!panel.Visible)panel.Show();}
    void Render(){
        string msg=(busy!=""?busy:phase);
        status.Text=msg;meter.Value=level;
        if(output.Text!=message)output.Text=message;
        panel.Render(msg+"   "+new string('▏',level/8)+(source==""?"":"   ·   "+source),query==""?heard.Text:query,
            message.Length>0?message:session==null?"Введите вопрос вручную или начните слушать.":"Жду обращения или Ctrl + Alt + J",(int)size.Value);
    }
    void Post(CancellationToken token,Action action){
        if(IsDisposed||token.IsCancellationRequested)return;
        try{BeginInvoke((Action)(()=>{if(!token.IsCancellationRequested&&!IsDisposed)action();}));}catch(InvalidOperationException){}
    }
    void Stop(){
        session?.Cancel();session=null;reply?.Cancel();reply=null;level=0;queued=0;inSpeech=false;manualNext=false;
        memory=new Conversation();sources.Enabled=true;start.Text="Начать";phase="Готов к работе";busy=source=message=query=heard.Text=manual="";panel.Hide();Render();
    }
    void Toggle(){
        if(session!=null){Stop();return;}
        var src=sources.SelectedItem as Source;
        if(src==null){RefreshList();phase="Выберите Zoom в списке и нажмите «Начать».";Render();return;}
        if(!File.Exists(Files.At("ggml-small.bin"))||!File.Exists(Files.At("whisper","whisper-cli.exe"))){phase="Для звука запустите Setup.exe.";Render();return;}
        session=new CancellationTokenSource();var ct=session.Token;
        start.Text="Стоп";sources.Enabled=false;phase="Подключаю "+src.Name;message=query=source="";ShowPanel();
        var queue=new BlockingCollection<Clip>(6);var vad=new Segmenter();
        vad.Level=(n,sound)=>Post(ct,()=>{level=n;inSpeech=sound;phase=queued>0?"Распознаю речь":sound?"Слышу речь":memory.Armed(DateTime.UtcNow)?"Жду вопрос":"Слушаю · "+src.Name;Render();});
        vad.Clip=(data,end,split)=>{
            Post(ct,()=>{queued++;phase="Распознаю речь";Render();});
            if(!queue.TryAdd(new Clip{Data=data,End=end,Split=split}))Post(ct,()=>{queued--;phase="Очередь переполнена. Повторите вопрос.";Render();});
        };
        Task.Run(()=>{try{Audio.Capture(src.Id,vad,()=>Post(ct,()=>{phase="Слушаю · "+src.Name;Render();}),ct);}
            catch(Exception ex){Post(ct,()=>{Stop();message="Не удалось захватить звук выбранного процесса. "+ex.GetBaseException().Message;Render();});}});
        Task.Run(async()=>{
            try{foreach(var clip in queue.GetConsumingEnumerable(ct)){
                ct.ThrowIfCancellationRequested();
                string text=await Audio.Recognize(clip.Data,lang,ct);var ended=DateTime.UtcNow.AddMilliseconds(clip.End-Segmenter.Now);
                Post(ct,()=>{queued--;heard.Text=text;
                    if(text.Length>0){
                        string q=memory.Hear(text,names.Text,ended,clip.Split);
                        if(manualNext && queued==0){manualNext=false;LastFromMemory();}
                        else if(auto.Checked && q!=null){manualNext=false;Ask(q,true);}
                        else if(memory.Armed(DateTime.UtcNow)&&busy==""){message="Обращение услышано. Жду вопрос…";query=source="";}
                    }else if(manualNext){manualNext=false;message="Повторіть, будь ласка, запитання.";}
                    Render();});
            }}catch(OperationCanceledException){}catch(Exception ex){Post(ct,()=>{Stop();message=ex.Message;Render();});}
        });
        Task.Run(async()=>{try{await Local.Answer(null,false,"",x=>{},ct);}catch(Exception ex){Post(ct,()=>{if(message=="")message=ex.Message;Render();});}});
    }
    void Manual(){if(input.Text.Trim()=="")return;manual=input.Text.Trim();manualTime=DateTime.UtcNow;Ask(manual,false);}
    void Last(){
        if(session!=null&&(queued>0||inSpeech)){manualNext=true;phase="Жду конец реплики";ShowPanel();return;}
        LastFromMemory();
    }
    void LastFromMemory(){
        var last=memory.Last(DateTime.UtcNow);memory.Consume();
        if(last!="")Ask(last,true);
        else if(session==null&&manual!=""&&(DateTime.UtcNow-manualTime).TotalSeconds<95)Ask(manual,false);
        else{message="Пока нет недавнего вопроса.";ShowPanel();}
    }
    async void Ask(string q,bool audio){
        reply?.Cancel();reply=new CancellationTokenSource();var ct=reply.Token;
        query=q;message=busy=source="";string context="";
        if(Regex.IsMatch(q,@"(?i)нерозбір|неразбор|\[.*?\]|…|\.{3}|\?\?")){message="Не розібрав ключове слово. Повторіть, будь ласка.";ShowPanel();return;}
        if(course.Checked){
            var direct=Study.Book.Lookup(q,audio,out context);
            if(direct!=null){message=direct;source="Конспект";ShowPanel();return;}
        }
        source=context==""?"Qwen":"Конспект + Qwen";busy="Готовлю ответ";ShowPanel();
        try{await Local.Answer(q,course.Checked,context,value=>Post(ct,()=>{message=value;busy="Пишу ответ";Render();}),ct);}
        catch(Exception e){if(!ct.IsCancellationRequested)message=e.GetBaseException().Message;}
        finally{if(!ct.IsCancellationRequested){busy="";Render();}}
    }
}
}
