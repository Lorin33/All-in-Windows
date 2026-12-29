using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using Timer=System.Windows.Forms.Timer;

partial class Island {
    ToolsHub toolsHub;
    sealed partial class Home {
        int editingKey=-1;
        string keyNote="";
        void EndBind(){
            if(editingKey<0)return;
            editingKey=-1;var hub=app.toolsHub;hub.Enable(hub.enabled);Invalidate();
        }
        bool BindKey(Keys key){
            if(editingKey<0)return false;
            Keys code=key&Keys.KeyCode;
            if(code==Keys.Escape){EndBind();return true;}
            if(code==Keys.ControlKey || code==Keys.ShiftKey || code==Keys.Menu)return true;
            if(code==Keys.Back)key=Keys.Control|Keys.Shift|(Keys)((int)Keys.F6+editingKey);
            else if(code==Keys.Delete)key=Keys.None;
            else if((key&Keys.Modifiers)==0 && (code<Keys.F1 || code>Keys.F24)){
                keyNote="Добавьте Ctrl, Alt или Shift";Invalidate();return true;
            }
            var hub=app.toolsHub;
            if(key!=Keys.None && Array.Exists(hub.binds,x=>x==key) && key!=hub.binds[editingKey]){
                keyNote="Уже назначено";Invalidate();return true;
            }
            if(key!=Keys.None && !hub.ProbeKey(editingKey,key)){
                keyNote="Занято в Windows";Invalidate();return true;
            }
            hub.binds[editingKey]=key;
            StoreTool("Bind"+editingKey,(int)key);
            EndBind();return true;
        }
        void ToolsPage(Graphics g){
            var hub=app.toolsHub;
            Section(g,83,261);
            for(int i=0;i<4;i++){
                int n=i,y=94+i*60;
                Txt(g,ToolsHub.labels[i],new Rectangle(254,y,320,31),16,white,true);
                Txt(g,ToolsHub.hints[i],new Rectangle(254,y+27,363,23),13,muted);
                bool on=i<3 && hub.windows[i].Visible;
                Button(g,627,y+7,143,i==3?"Выделить":on?"Скрыть":"Показать",delegate{hub.Run(n);},!on);
            }
            Section(g,355,246);
            Toggle(g,248,363,530,editingKey<0?"Горячие клавиши · нажмите сочетание для смены":"Esc — отмена     Del — убрать     Backspace — сброс",hub.enabled,delegate{
                hub.Enable(!hub.enabled);SetOption("ToolsKeys",hub.enabled);
            });
            for(int i=0;i<5;i++){
                int n=i;
                bool busy=hub.enabled && hub.binds[i]!=Keys.None && !hub.bound[i];
                bool edit=i==editingKey;
                Txt(g,ToolsHub.labels[i],new Rectangle(255,412+i*35,290,31),14,white);
                var r=new Rectangle(550,412+i*35,218,30);
                Fill(g,r,9,edit?C(0x23534d):r.Contains(pointer)?C(0x394659):C(0x293142));
                string name=hub.binds[i]==Keys.None?"Не назначено":new KeysConverter().ConvertToString(hub.binds[i]);
                Txt(g,edit?keyNote:((busy && editingKey<0?"Занято · ":"")+name),r,13,edit?mint:busy && editingKey<0?C(0xffbf7c):white,true,1);
                Hit(r,delegate{editingKey=n;keyNote="Нажмите клавиши…";hub.Suspend();});
            }
        }
    }

    sealed class ToolsHub:NativeWindow,IDisposable {
        public static readonly string[] labels={"Часы, таймер и секундомер","Заметки и задачи","Раскладка и нажатия","Снимок области","Открыть утилиты"};
        public static readonly string[] hints={"Переключайте режимы на виджете","Список, чек-лист и бартер с закреплением","Язык, Caps / Num и счётчики игровых клавиш","Папка из настроек и копия в буфере"};
        public readonly FloatPanel[] windows={new TimePanel(),new NotesPanel(),new KeysPanel()};
        public bool enabled;
        public readonly bool[] bound=new bool[5];
        public string shots;
        Island host;
        bool capturing;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        public void Init(Island app){
            host=app;
            using(var k=Registry.CurrentUser.OpenSubKey(prefs))shots=k==null?null:k.GetValue("ScreenFolder") as string;
            if(String.IsNullOrWhiteSpace(shots))shots=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"All in Windows");
            for(int i=0;i<5;i++)binds[i]=(Keys)ToolInt("Bind"+i,(int)(Keys.Control|Keys.Shift|(Keys)((int)Keys.F6+i)));
#if !WINTOOL_TEST
            for(int i=0;i<windows.Length;i++)if(ToolInt("WidgetShow"+i,0)==1){windows[i].Place(i);windows[i].Show();}
#endif
            CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
            foreach(var w in windows)w.VisibleChanged+=delegate{if(host.panel!=null && !host.panel.IsDisposed)host.panel.Invalidate();};
            Enable(app.Read("ToolsKeys",0,0,1)!=0);
        }
        public readonly Keys[] binds=new Keys[5];
        public bool TryKey(int i,Keys key){
#if WINTOOL_TEST
            return held.Add(i);
#else
            uint mods=0x4000;
            if((key&Keys.Control)!=0)mods|=2;
            if((key&Keys.Shift)!=0)mods|=4;
            if((key&Keys.Alt)!=0)mods|=1;
            return RegisterHotKey(Handle,i+1,mods,(uint)(key&Keys.KeyCode));
#endif
        }
        public bool ProbeKey(int i,Keys key){
            if(!TryKey(i,key))return false;
            ReleaseKey(i);return true;
        }
        void ReleaseKey(int i){
#if WINTOOL_TEST
            held.Remove(i);
#else
            UnregisterHotKey(Handle,i+1);
#endif
        }
#if WINTOOL_TEST
        readonly System.Collections.Generic.HashSet<int> held=new System.Collections.Generic.HashSet<int>();
#endif
        public void Suspend(){
            for(int i=0;i<5;i++){
                if(bound[i])ReleaseKey(i);
                bound[i]=false;
            }
        }
        public void Enable(bool value){
            Suspend();enabled=value;
            if(value)for(int i=0;i<5;i++)if(binds[i]!=Keys.None)bound[i]=TryKey(i,binds[i]);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x312){
                int n=m.WParam.ToInt32()-1;
                if(n>=0 && n<5 && bound[n])Run(n);
                return;
            }
            base.WndProc(ref m);
        }
        public void Run(int n){
            if(capturing)return;
            if(n<3){
                var w=windows[n];
                if(w.Visible)w.Hide();else{w.Place(n);w.Show();}
            }else if(n==4)host.Go(6);
            else CaptureArea();
        }
        void CaptureArea(){
#if !WINTOOL_TEST
            capturing=true;
            var panel=host.panel;
            bool restore=panel!=null && panel.Visible && panel.WindowState!=FormWindowState.Minimized;
            if(restore)panel.Hide();
            var delay=new Timer{Interval=95};
            delay.Tick+=delegate{
                delay.Dispose();
                try{
                    if(host.exiting)return;
                    using(var capture=new AreaPicker()){
                        if(capture.ShowDialog()!=DialogResult.OK)return;
                        using(var image=capture.Selection()){
                            var folder=shots;
                            Directory.CreateDirectory(folder);
                            string path=Path.Combine(folder,DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff")+".png");
                            image.Save(path,System.Drawing.Imaging.ImageFormat.Png);
                            try{Clipboard.SetImage(image);}catch(ExternalException){MessageBox.Show("Буфер обмена занят. Снимок сохранён в "+path);}
                            host.tray.ShowBalloonTip(2200,"Снимок сохранён",path,ToolTipIcon.Info);
                        }
                    }
                }catch(Exception e){MessageBox.Show(e.Message,"Снимок области");}
                finally{capturing=false;if(restore && !host.exiting && !panel.IsDisposed)panel.Show();}
            };
            delay.Start();
#endif
        }
        public void Dispose(){Enable(false);DestroyHandle();foreach(var w in windows)w.Dispose();}
    }

    static int ToolInt(string key,int fallback){
        using(var k=Registry.CurrentUser.OpenSubKey(prefs)){
            object v=k==null?null:k.GetValue(key);return v is int?(int)v:fallback;
        }
    }
    static void StoreTool(string key,object value){
        using(var k=Registry.CurrentUser.CreateSubKey(prefs))k.SetValue(key,value);
    }
    sealed class SmoothLabel:Label {
        public SmoothLabel(){DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Txt(g,Text,ClientRectangle,(int)Math.Round(Font.SizeInPoints*96/72),ForeColor,Font.Bold,TextAlign==ContentAlignment.MiddleCenter?1:0,Font.Name);
        }
    }
    sealed class ToolButton:Button {
        public ToolButton(){DoubleBuffered=true;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Parent.BackColor);
            bool hot=ClientRectangle.Contains(PointToClient(Cursor.Position));
            Fill(g,ClientRectangle,9,hot?ControlPaint.Light(BackColor,.18f):BackColor);
            Txt(g,Text,ClientRectangle,Height<27?11:13,Enabled?ForeColor:Color.Gray,true,1,Text=="\uE72E" || Text=="\uE785"?"Segoe MDL2 Assets":"Segoe UI");
        }
    }
    class FloatPanel:Form {
        protected readonly Color ink=C(0xf3f6fc),mintInk=C(0x64e2c5),field=C(0x164449);
        protected readonly Timer pulse=new Timer();
        public readonly Label title;
        protected float ratio=1;
        bool locked,folded;
        Size natural;
        readonly System.Collections.Generic.Dictionary<Control,Rectangle> originals=new System.Collections.Generic.Dictionary<Control,Rectangle>();
        Button lockButton,foldButton,scaleButton;
        protected void SetupPanel(){
            natural=ClientSize;
            lockButton=Btn("",Width-137,5,30,28,delegate{locked=!locked;ApplyPanel();});
            foldButton=Btn("",Width-104,5,30,28,delegate{folded=!folded;ApplyPanel();});
            scaleButton=Btn("",Width-71,5,30,28,delegate{ratio=ratio==1?.85f:ratio<1?1.2f:1;ApplyPanel();});
            foreach(Control c in Controls)originals[c]=c.Bounds;
            locked=ToolInt(Text+"Locked",0)==1;folded=ToolInt(Text+"Fold",0)==1;
            ratio=Math.Max(85,Math.Min(120,ToolInt(Text+"Size",100)))/100f;
            ApplyPanel();
        }
        protected int U(int n){return (int)Math.Round(n*ratio);}
        protected virtual void LayoutBody(){}
        protected bool Compact{get{return folded;}}
        protected virtual int BodyHeight{get{return natural.Height;}}
        protected void ApplyPanel(){
            SuspendLayout();
            foreach(var pair in originals){
                var r=pair.Value;pair.Key.Bounds=new Rectangle(U(r.X),U(r.Y),U(r.Width),U(r.Height));
            }
            ClientSize=new Size(U(natural.Width),U(folded?39:BodyHeight));
            using(var path=Round(ClientRectangle,26))Region=new Region(path);
            title.Cursor=locked?Cursors.Default:Cursors.SizeAll;
            lockButton.Text=locked?"\uE72E":"\uE785";lockButton.ForeColor=locked?mintInk:ink;
            foldButton.Text=folded?"▾":"▴";scaleButton.Text=ratio==1?"↘":ratio<1?"↗":"1×";
            LayoutBody();ResumeLayout(true);
            if(Visible){
                var r=Screen.FromControl(this).WorkingArea;
                Location=new Point(Math.Max(r.Left,Math.Min(Left,r.Right-Width)),Math.Max(r.Top,Math.Min(Top,r.Bottom-Height)));
                StoreTool(Text+"X",Left);StoreTool(Text+"Y",Top);
            }
            StoreTool(Text+"Locked",locked?1:0);StoreTool(Text+"Fold",folded?1:0);StoreTool(Text+"Size",U(100));Invalidate(true);
        }
        Point anchor;
        protected FloatPanel(string name,int w,int h){
            Text=name;ClientSize=new Size(w,h);AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;BackColor=surfaces[Math.Max(0,Math.Min(surfaces.Length-1,ToolInt("StatsThemePalette",2)))];field=ControlPaint.Light(BackColor,.12f);ForeColor=ink;
            Font=new Font("Segoe UI",10f);
            using(var path=Round(ClientRectangle,28))Region=new Region(path);
            title=Caption(name,13,4,w-152,31);title.ForeColor=mintInk;title.Cursor=Cursors.SizeAll;
            title.MouseDown+=delegate(object o,MouseEventArgs e){anchor=e.Location;};
            title.MouseMove+=delegate(object o,MouseEventArgs e){
                if(!locked && e.Button==MouseButtons.Left && title.Capture)Location=new Point(Left+e.X-anchor.X,Top+e.Y-anchor.Y);
            };
            Btn("×",w-38,5,30,28,Hide);
            title.MouseUp+=delegate{StoreTool(name+"X",Left);StoreTool(name+"Y",Top);};
            VisibleChanged+=delegate{if(!Disposing && !IsDisposed)StoreTool("WidgetShow"+(this is TimePanel?0:this is NotesPanel?1:2),Visible?1:0);};
            FormClosing+=delegate(object o,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path=Round(new Rectangle(1,1,Width-3,Height-3),26))
            using(var p=new Pen(Color.FromArgb(120,mintInk)))e.Graphics.DrawPath(p,path);
        }
        public void Place(int n){
            var saved=new Point(ToolInt(Text+"X",-100000),ToolInt(Text+"Y",-100000));
            if(Screen.FromPoint(saved).WorkingArea.Contains(new Rectangle(saved,Size))){Location=saved;return;}
            if(Created && Screen.FromControl(this).WorkingArea.IntersectsWith(new Rectangle(Left,Top,Width,30)))return;
            var r=Screen.FromPoint(Cursor.Position).WorkingArea;
            Location=new Point(r.Right-Width-18,Math.Min(r.Bottom-Height,r.Top+48+new[]{0,206,579}[n]));
        }
        protected Label Caption(string text,int x,int y,int w,int h){
            var l=new SmoothLabel{Text=text,Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            Controls.Add(l);return l;
        }
        protected Button Btn(string name,int x,int y,int width,int height,Action click){
            var b=new ToolButton{Text=name,Bounds=new Rectangle(x,y,width,height),FlatStyle=FlatStyle.Flat,BackColor=field,ForeColor=ink,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;b.Click+=delegate{click();};Controls.Add(b);return b;
        }
        protected override void Dispose(bool disposing){if(disposing)pulse.Dispose();base.Dispose(disposing);}
    }

    sealed class TimePanel:FloatPanel {
        readonly Stopwatch[] watches={new Stopwatch(),new Stopwatch(),new Stopwatch()};
        readonly Label face;
        readonly TextBox minuteEntry;
        int minutes;
        readonly Button less,more;
        readonly Button toggle,reset;
        readonly Button[] modes=new Button[3];
        int mode;
        readonly long[] savedMs=new long[3];
        bool finished;
        public TimePanel():base("Время",348,186){
            for(int i=0;i<3;i++){int n=i;modes[i]=Btn(new[]{"Часы","Таймер","Секундомер"}[i],12+i*109,40,105,30,delegate{SelectMode(n);});}
            face=Caption("",10,71,328,58);face.Font=new Font("Segoe UI",25f,FontStyle.Bold);face.TextAlign=ContentAlignment.MiddleCenter;
            minutes=Math.Max(1,Math.Min(1440,ToolInt("TimerMinutes",5)));
            minuteEntry=new TextBox{Text=minutes.ToString(),Bounds=new Rectangle(42,141,52,25),MaxLength=4,TextAlign=HorizontalAlignment.Center,
                BorderStyle=BorderStyle.None,BackColor=field,ForeColor=mintInk,Font=new Font("Segoe UI",11f,FontStyle.Bold)};
            Controls.Add(minuteEntry);
            minuteEntry.KeyPress+=delegate(object sender,KeyPressEventArgs e){if(!Char.IsControl(e.KeyChar) && !Char.IsDigit(e.KeyChar))e.Handled=true;};
            minuteEntry.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter){CommitMinutes();toggle.Focus();e.SuppressKeyPress=true;}
            };
            minuteEntry.Leave+=delegate{CommitMinutes();};
            less=Btn("−",8,134,29,34,delegate{SetMinutes(minutes-1);});
            more=Btn("+",99,134,29,34,delegate{SetMinutes(minutes+1);});
            toggle=Btn("Старт",132,134,99,34,delegate{
                if(finished && mode==1){finished=false;savedMs[1]=0;watches[1].Reset();}
                if(watches[mode].IsRunning)watches[mode].Stop();else watches[mode].Start();
                RefreshTime();
            });
            reset=Btn("Сброс",237,134,98,34,delegate{savedMs[mode]=0;watches[mode].Reset();if(mode==1)finished=false;RefreshTime();});

            for(int i=1;i<=2;i++)savedMs[i]=Math.Max(0,ToolInt("TimeMs"+i,0));
            pulse.Interval=100;pulse.Tick+=delegate{RefreshTime();};
            SetupPanel();VisibleChanged+=delegate{RefreshTime();};SelectMode(Math.Max(0,Math.Min(2,ToolInt("TimeMode",0))));
        }
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed)for(int i=1;i<=2;i++)
                StoreTool("TimeMs"+i,(int)(i==1 && finished?0:Math.Min(int.MaxValue,savedMs[i]+watches[i].ElapsedMilliseconds)));
            base.Dispose(disposing);
        }
        void CommitMinutes(){
            int n;SetMinutes(int.TryParse(minuteEntry.Text,out n)?n:minutes);
        }
        void SetMinutes(int n){
            minutes=Math.Max(1,Math.Min(1440,n));minuteEntry.Text=minutes.ToString();
            StoreTool("TimerMinutes",minutes);RefreshTime();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(mode!=1 || Compact)return;
            var g=e.Graphics;
            Fill(g,new Rectangle(U(39),U(134),U(58),U(34)),U(9),field);
            var track=new Rectangle(U(14),U(125),U(320),U(3));
            Fill(g,track,2,field);
            track.Width=(int)(track.Width*Math.Max(0,1-(savedMs[1]+watches[1].ElapsedMilliseconds)/(minutes*60000.0)));
            if(track.Width>1)Fill(g,track,2,mintInk);
        }
        void SelectMode(int n){
            mode=n;StoreTool("TimeMode",n);for(int i=0;i<3;i++)modes[i].ForeColor=i==mode?mintInk:ink;
            minuteEntry.Visible=less.Visible=more.Visible=n==1;toggle.Visible=reset.Visible=n!=0;
            LayoutBody();RefreshTime();Invalidate();
        }
        protected override void LayoutBody(){
            minuteEntry.Top=U(151)-minuteEntry.Height/2;
            if(Compact)title.Text=face.Text;
            face.Top=U(mode==0?89:71);
            if(Math.Abs(face.Font.Size-25*ratio)>.1f)face.Font=new Font("Segoe UI",25*ratio,FontStyle.Bold);
        }
        void RefreshTime(){
            pulse.Interval=Visible && mode==2 && watches[2].IsRunning?16:100;
            var left=TimeSpan.FromMinutes(minutes)-watches[1].Elapsed-TimeSpan.FromMilliseconds(savedMs[1]);
            if(left<=TimeSpan.Zero && watches[1].IsRunning){
                watches[1].Stop();finished=true;title.Text="Время истекло";System.Media.SystemSounds.Exclamation.Play();
                if(!Visible)Show();
            }
            if(!finished)title.Text=mode==1?"Таймер · минуты":"Время";
            less.Enabled=more.Enabled=minuteEntry.Enabled=watches[1].ElapsedTicks==0 && savedMs[1]==0;
            var watch=watches[mode];
            toggle.Text=watch.IsRunning?"Пауза":"Старт";
            face.ForeColor=finished && mode==1?mintInk:ink;
            var t=mode==1?TimeSpan.FromSeconds(Math.Max(0,Math.Ceiling(left.TotalSeconds))):watch.Elapsed+TimeSpan.FromMilliseconds(savedMs[mode]);
            face.Text=mode==0?DateTime.Now.ToString("HH:mm:ss"):String.Format("{0:00}:{1:00}:{2:00}",(int)t.TotalHours,t.Minutes,t.Seconds)+(mode==2?"."+((int)t.Milliseconds/10).ToString("00"):"");
            if(Compact && !finished)title.Text=face.Text;
            if(mode==1 && Visible && !Compact)Invalidate(new Rectangle(0,U(124),Width,U(6)));
            pulse.Enabled=Visible || watches[1].IsRunning;
        }
    }

    sealed class NotesPanel:FloatPanel {
        readonly TextBox memo,input;
        readonly CheckedListBox tasks;
        readonly ListBox barter;
        readonly NumericUpDown goal;
        readonly Button[] tabs=new Button[3];
        readonly Button add,remove,pin,plus,minus,editTrade;
        int view;
        public sealed class Item {
            public string name,category="";
            public int count,total;
            public bool pinned;
            public override string ToString(){return (pinned?"★  ":"")+(count>=total?"✓  ":"")+count+" / "+total+"    "+(category==""?"":"["+category+"] ")+name;}
        }
        public NotesPanel():base("Заметки и задачи",380,365){
            for(int i=0;i<3;i++){int n=i;tabs[i]=Btn(new[]{"Список","Чек-лист","Бартер"}[i],14+119*i,42,114,32,delegate{Switch(n);});}
            memo=new TextBox{Multiline=true,Bounds=new Rectangle(15,86,350,261),ScrollBars=ScrollBars.Vertical,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.None,AcceptsReturn=true};
            input=new TextBox{Bounds=new Rectangle(15,90,183,28),BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,MaxLength=180};
            tasks=new CheckedListBox{Bounds=new Rectangle(15,129,350,177),CheckOnClick=true,IntegralHeight=false,HorizontalScrollbar=true,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.None};
            barter=new ListBox{Bounds=tasks.Bounds,IntegralHeight=false,HorizontalScrollbar=true,BackColor=field,ForeColor=ink,BorderStyle=BorderStyle.None};
            goal=new NumericUpDown{Bounds=new Rectangle(203,90,67,28),Minimum=1,Maximum=99999,Value=1,BackColor=field,ForeColor=ink};
            Controls.AddRange(new Control[]{memo,input,tasks,barter,goal});
            add=Btn("Добавить",275,86,91,31,AddTask);
            minus=Btn("−",14,317,44,32,delegate{Step(-1);});
            plus=Btn("+",62,317,44,32,delegate{Step(1);});
            pin=Btn("Закрепить",110,317,126,32,Pin);
            remove=Btn("Удалить",240,317,126,32,delegate{
                ListBox list=view==1?tasks:barter;
                if(list.SelectedIndex<0)return;
                list.Items.RemoveAt(list.SelectedIndex);SaveNotes();
            });
            editTrade=Btn("Количество и категория",14,273,352,34,EditTrade);
            barter.Height=132;barter.DoubleClick+=delegate{EditTrade();};
            barter.SelectedIndexChanged+=delegate{var v=barter.SelectedItem as Item;pin.Text=v!=null && v.pinned?"Открепить":"Закрепить";};
            input.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;AddTask();}};
            using(var key=Registry.CurrentUser.OpenSubKey(prefs)){
                if(key!=null){
                    memo.Text=key.GetValue("Memo") as string??"";
                    foreach(string item in key.GetValue("Todo") as string[]??new string[0])
                        if(item.Length>1)tasks.Items.Add(item.Substring(1),item[0]=='1');
                    var groups=key.GetValue("TradeCategories") as string[]??new string[0];
                    foreach(string row in key.GetValue("Trades") as string[]??new string[0]){
                        string[] f=row.Split(new[]{'|'},4);int done,max;
                        if(f.Length==4 && int.TryParse(f[1],out done) && int.TryParse(f[2],out max) && max>0)
                            barter.Items.Add(new Item{category=groups.Length>barter.Items.Count?groups[barter.Items.Count].Substring(groups[barter.Items.Count].StartsWith("@")?1:0):"",pinned=f[0]=="1",count=done,total=max,name=f[3]});
                    }
                }
            }
            pulse.Interval=400;pulse.Tick+=delegate{SaveNotes();};
            memo.TextChanged+=delegate{pulse.Stop();pulse.Start();};
            tasks.ItemCheck+=delegate{pulse.Start();};
            VisibleChanged+=delegate{if(!Visible && !Disposing)SaveNotes();};
            SetupPanel();Switch(Math.Max(0,Math.Min(2,ToolInt("NotesView",0))));
        }
        void Switch(int n){
            view=n;
            for(int i=0;i<3;i++)tabs[i].ForeColor=i==n?mintInk:ink;
            memo.Visible=n==0;tasks.Visible=n==1;
            editTrade.Visible=goal.Visible=barter.Visible=minus.Visible=plus.Visible=n==2;
            input.Visible=add.Visible=remove.Visible=pin.Visible=n!=0;
            LayoutBody();
            title.Text=n==2?"Бартер · предмет и цель":"Заметки и задачи";
            pin.Text=n==1?"Наверх":barter.SelectedItem!=null && ((Item)barter.SelectedItem).pinned?"Открепить":"Закрепить";
            StoreTool("NotesView",view);
        }
        protected override void LayoutBody(){input.Width=U(view==1?255:183);}
        void EditTrade(){
            int index=barter.SelectedIndex;
            if(index<0){MessageBox.Show(this,"Выберите предмет в списке.","Бартер");return;}
            var item=(Item)barter.Items[index];
            using(var dialog=new Form{Text=item.name,ClientSize=new Size(342,205),FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=ink,Font=Font,TopMost=true}){
                var category=new ComboBox{Bounds=new Rectangle(16,39,308,32),Text=item.category,BackColor=field,ForeColor=ink,MaxLength=50};
                foreach(Item other in barter.Items)if(other.category!="" && !category.Items.Contains(other.category))category.Items.Add(other.category);
                var amount=new NumericUpDown{Bounds=new Rectangle(16,110,308,30),Maximum=item.total,BackColor=field,ForeColor=ink};
                var addCount=new Button{Text="Прибавить",Bounds=new Rectangle(16,154,148,36),FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Yes};
                var setCount=new Button{Text="Установить",Bounds=new Rectangle(176,154,148,36),FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.OK};
                dialog.Controls.AddRange(new Control[]{new Label{Text="Категория · выберите или введите",Bounds=new Rectangle(16,11,308,25)},category,
                    new Label{Text="Количество · сейчас "+item.count+" из "+item.total,Bounds=new Rectangle(16,82,308,25)},amount,addCount,setCount});
                dialog.AcceptButton=addCount;
                var result=dialog.ShowDialog(this);
                if(result!=DialogResult.Yes && result!=DialogResult.OK)return;
                item.category=category.Text.Trim();
                item.count=Math.Min(item.total,(result==DialogResult.Yes?item.count:0)+(int)amount.Value);
                barter.Items[index]=item;barter.SelectedIndex=index;SaveNotes();
            }
        }
        void Step(int delta){
            int i=barter.SelectedIndex;if(i<0)return;
            var item=(Item)barter.Items[i];item.count=Math.Max(0,Math.Min(item.total,item.count+delta));
            barter.Items[i]=item;barter.SelectedIndex=i;SaveNotes();
        }
        void Pin(){
            if(view==1 && tasks.SelectedIndex>=0){
                int i=tasks.SelectedIndex;var item=tasks.Items[i];bool check=tasks.GetItemChecked(i);
                tasks.Items.RemoveAt(i);tasks.Items.Insert(0,item);tasks.SetItemChecked(0,check);tasks.SelectedIndex=0;
            }else if(view==2 && barter.SelectedIndex>=0){
                var item=(Item)barter.SelectedItem;item.pinned=!item.pinned;
                barter.Items.Remove(item);barter.Items.Insert(item.pinned?0:barter.Items.Count,item);barter.SelectedItem=item;
            }
            SaveNotes();
        }
        void AddTask(){
            string text=input.Text.Trim();if(text=="")return;
            if(view==1)tasks.SelectedIndex=tasks.Items.Add(text);
            else barter.SelectedIndex=barter.Items.Add(new Item{name=text,total=(int)goal.Value});
            input.Clear();SaveNotes();input.Focus();
        }
        void SaveNotes(){
            pulse.Stop();
            try{
                var rows=new string[tasks.Items.Count];
                for(int i=0;i<rows.Length;i++)rows[i]=(tasks.GetItemChecked(i)?"1":"0")+tasks.Items[i];
                var trades=new string[barter.Items.Count];var groups=new string[trades.Length];
                for(int i=0;i<trades.Length;i++){
                    var t=(Item)barter.Items[i];groups[i]="@"+t.category;trades[i]=(t.pinned?"1":"0")+"|"+t.count+"|"+t.total+"|"+t.name;
                }
                using(var key=Registry.CurrentUser.CreateSubKey(prefs)){
                    key.SetValue("Memo",memo.Text);key.SetValue("Todo",rows,RegistryValueKind.MultiString);key.SetValue("Trades",trades,RegistryValueKind.MultiString);key.SetValue("TradeCategories",groups,RegistryValueKind.MultiString);
                }
            }catch(Exception){title.Text="Не удалось сохранить заметки";}
        }
        protected override void Dispose(bool disposing){if(disposing && !IsDisposed && tasks!=null)SaveNotes();base.Dispose(disposing);}
    }

    sealed class KeysPanel:FloatPanel {
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint threadId);
        readonly Label caps,num;
        // Only sample the displayed controls. No input events, history or text.
        readonly Keys[] keys={Keys.Q,Keys.W,Keys.E,Keys.R,Keys.A,Keys.S,Keys.D,Keys.F,Keys.ShiftKey,Keys.Space,Keys.ControlKey,Keys.LButton,Keys.RButton,Keys.Z,Keys.X,Keys.C,Keys.V};
        readonly string[] names={"Q","W","E","R","A","S","D","F","Shift","Space","Ctrl","ЛКМ","ПКМ","Z","X","C","V"};
        readonly bool[] down=new bool[17];
        readonly int[] counts=new int[17];
        int ticks,mask=ToolInt("KeyMask",131071);
        readonly int[] order={0,1,2,3,4,5,6,7,13,14,15,16,8,9,10,11,12};
        void ConfigureKeys(){
            using(var dialog=new Form{Text="Отображаемые клавиши",FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.CenterParent,TopMost=true,ClientSize=new Size(356,263),Font=Font,BackColor=BackColor,ForeColor=ink}){
                int draft=mask,slot=0;
                var buttons=new Button[keys.Length];
                Action refresh=delegate{
                    foreach(int i in order){
                        bool shown=(draft&(1<<i))!=0;
                        buttons[i].BackColor=shown?mintInk:field;
                        buttons[i].ForeColor=shown?BackColor:ink;
                    }
                };
                foreach(int i in order){
                    int w=slot<12?82:66;
                    var b=new ToolButton{Text=names[i],Bounds=new Rectangle(14+(slot<12?slot%4:slot-12)*w,14+(slot<12?slot/4:3)*43,w-5,38)};
                    buttons[i]=b;dialog.Controls.Add(b);
                    b.Click+=delegate{draft^=1<<i;refresh();};slot++;
                }
                refresh();
                var all=new ToolButton{Text="Все",Bounds=new Rectangle(14,206,64,39),BackColor=field};
                all.Click+=delegate{draft=(1<<keys.Length)-1;refresh();};
                var clear=new ToolButton{Text="Очистить",Bounds=new Rectangle(83,206,98,39),BackColor=field};
                clear.Click+=delegate{draft=0;refresh();};
                var apply=new ToolButton{Text="Сохранить",Bounds=new Rectangle(186,206,151,39),BackColor=field,ForeColor=mintInk,DialogResult=DialogResult.OK};
                dialog.Controls.AddRange(new Control[]{all,clear,apply});dialog.AcceptButton=apply;
                configuring=true;
                try{
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    mask=draft;StoreTool("KeyMask",mask);
                    Array.Clear(down,0,down.Length);
                    ApplyPanel();
                }finally{configuring=false;}
            }
        }
        bool configuring;
        protected override int BodyHeight{
            get{
                int active=0;
                foreach(int i in order)if((mask&(1<<i))!=0)active++;
                return active==0?39:50+52*Math.Min(4,(active+3)/4);
            }
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000;return cp;}}
        public KeysPanel():base("—",390,258){
            title.Width=43;caps=Caption("CAPS",53,4,48,31);num=Caption("NUM",101,4,43,31);
            Btn("⚙",145,5,36,28,ConfigureKeys);
            for(int i=0;i<counts.Length;i++)counts[i]=ToolInt("KeyTotal"+i,0);
            Btn("Сброс",184,5,65,28,delegate{Array.Clear(counts,0,counts.Length);SaveTotals();Invalidate();});
            SetupPanel();pulse.Interval=16;pulse.Tick+=delegate{Sample();};
            VisibleChanged+=delegate{pulse.Enabled=Visible;if(Visible){ticks=0;Sample();}else SaveTotals();};
        }
        void SaveTotals(){
            for(int i=0;i<counts.Length;i++)StoreTool("KeyTotal"+i,counts[i]);
        }
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed)SaveTotals();
            base.Dispose(disposing);
        }
        public bool UpdateKey(int i,bool pressed){
            if(Compact || (mask&(1<<i))==0 || down[i]==pressed)return false;
            down[i]=pressed;if(pressed)counts[i]++;return true;
        }
        void Sample(){
            pulse.Interval=Compact || mask==0?200:16;
            if(Compact || mask==0 || ticks++%12==0)ReadKeys();
            if(Compact || mask==0 || configuring)return;
#if !WINTOOL_TEST
            bool changed=false;
            for(int i=0;i<keys.Length;i++)if((mask&(1<<i))!=0)changed|=UpdateKey(i,GetAsyncKeyState((int)keys[i])<0);
            if(changed)Invalidate();
#endif
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if(Compact || mask==0)return;
            g.ScaleTransform(ratio,ratio);
            int slot=0;
            foreach(int i in order){
                if((mask&(1<<i))==0)continue;
                int cols=slot<12?4:5,w=365/cols;
                var r=new Rectangle(13+(slot<12?slot%4:slot-12)*w,42+(slot<12?slot/4:3)*52,w-5,47);
                slot++;
                Fill(g,r,10,down[i]?mintInk:field);
                Txt(g,names[i],new Rectangle(r.X,r.Y+1,r.Width,24),15,down[i]?BackColor:ink,true,1);
                Txt(g,counts[i].ToString(),new Rectangle(r.X,r.Y+22,r.Width,22),13,down[i]?BackColor:mintInk,false,1);
            }
        }
        void ReadKeys(){
            uint pid;var layout=GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(),out pid));
            try{title.Text=System.Globalization.CultureInfo.GetCultureInfo((int)(layout.ToInt64()&65535)).TwoLetterISOLanguageName.ToUpperInvariant();}
            catch(ArgumentException){title.Text="—";}
            caps.ForeColor=Control.IsKeyLocked(Keys.CapsLock)?mintInk:C(0x8995ac);
            num.ForeColor=Control.IsKeyLocked(Keys.NumLock)?mintInk:C(0x8995ac);
        }
    }

    sealed class AreaPicker:Form {
        Bitmap frame,shade;
        Point origin;
        Rectangle area;
        bool selecting;
        public AreaPicker(){
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
            TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;Cursor=Cursors.Cross;
            var bounds=SystemInformation.VirtualScreen;
            MaximumSize=bounds.Size;Bounds=bounds;
            frame=new Bitmap(bounds.Width,bounds.Height);
            try{using(var g=Graphics.FromImage(frame))g.CopyFromScreen(bounds.Location,Point.Empty,bounds.Size);}
            catch{frame.Dispose();throw;}
            shade=(Bitmap)frame.Clone();
            using(var g=Graphics.FromImage(shade))
            using(var b=new SolidBrush(Color.FromArgb(110,0,0,0)))g.FillRectangle(b,0,0,shade.Width,shade.Height);
            Shown+=delegate{Bounds=bounds;Activate();};
            KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Escape)DialogResult=DialogResult.Cancel;};
            MouseDown+=delegate(object o,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left){DialogResult=DialogResult.Cancel;return;}
                origin=e.Location;selecting=true;Capture=true;
            };
            MouseMove+=delegate(object o,MouseEventArgs e){if(selecting){
                var old=area;area=Box(origin,e.Location,ClientRectangle);
                if(old==area)return;
                if(old.Width==0 || old.Height==0 || area.Width==0 || area.Height==0){Invalidate();return;}
                using(var dirty=new Region(Rectangle.Inflate(old,3,3))){
                    dirty.Union(Rectangle.Inflate(area,3,3));
                    var same=Rectangle.Intersect(old,area);
                    if(same.Width>6 && same.Height>6)dirty.Exclude(Rectangle.Inflate(same,-3,-3));
                    Invalidate(dirty);
                }
            }};
            MouseUp+=delegate(object o,MouseEventArgs e){
                if(!selecting)return;
                area=Box(origin,e.Location,ClientRectangle);selecting=false;Capture=false;
                if(area.Width>1 && area.Height>1)DialogResult=DialogResult.OK;
            };
        }
        public static Rectangle Box(Point a,Point b,Rectangle bounds){
            return Rectangle.Intersect(bounds,Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y)));
        }
        public Bitmap Selection(){return frame.Clone(area,frame.PixelFormat);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var clip=e.ClipRectangle;
            g.DrawImage(shade,clip,clip,GraphicsUnit.Pixel);
            if(area.Width>0 && area.Height>0){
                var part=Rectangle.Intersect(area,clip);if(part.Width>0 && part.Height>0)g.DrawImage(frame,part,part,GraphicsUnit.Pixel);
                using(var p=new Pen(accents[0],2))g.DrawRectangle(p,area);
            }else{
                var r=Screen.FromPoint(Cursor.Position).Bounds;
                var tip=new Rectangle(r.Left-Left+r.Width/2-195,r.Top-Top+35,390,44);
                Fill(g,tip,13,C(0x191d27));Txt(g,"Выделите область мышью   ·   Esc — отмена",tip,15,Color.White,true,1);
            }
        }
        protected override void Dispose(bool disposing){if(disposing && shade!=null){shade.Dispose();shade=null;}if(disposing && frame!=null){frame.Dispose();frame=null;}base.Dispose(disposing);}
    }
}
