using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Accessibility;
using Microsoft.Win32;

partial class Island {
    bool showVPN,showZap,folderMode,vpnRunning,zapRunning,happReady,zapReady;
    string happ,zap;
    int vpnMode,cols,folderColor,folderTheme,folderScale=100;
    QuickLinks quick;
    readonly Stopwatch statusClock=Stopwatch.StartNew();
    void InitExtras(){
        showVPN=Read("ShowVPN",1,0,1)!=0;showZap=Read("ShowZapret",1,0,1)!=0;
        folderMode=Read("DesktopFolders",1,0,1)!=0;
        cols=Read("GridColumns",4,3,6);folderColor=Read("GridAccent",0,0,5);
        folderTheme=Read("GridTheme",0,0,surfaces.Length-1);folderScale=Read("GridScale",100,minScale,maxScale);
        tunnel=Read("TunnelMode",0,0,2);
        vpnMode=Read("HappAction",0,0,3);
        var vpn=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"FlyFrogLLC\Happ\Happ.exe");
        var bat=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),@"Zapret\general.bat");
        using(var k=Registry.CurrentUser.CreateSubKey(prefs)){
            happ=k.GetValue("HappPath") as string??vpn;
            zap=k.GetValue("ZapretStrategy") as string??bat;
        }
        quick=new QuickLinks(this);CheckStatus();
        mouseProc=FolderClick;
    }
    void SaveExtras(){
        using(var k=Registry.CurrentUser.CreateSubKey(prefs)){
            k.SetValue("GridTheme",folderTheme);k.SetValue("GridScale",folderScale);
            k.SetValue("TunnelMode",tunnel);
            k.SetValue("HappPath",happ);k.SetValue("HappAction",vpnMode);k.SetValue("ZapretStrategy",zap);
            k.SetValue("ShowVPN",showVPN?1:0);k.SetValue("ShowZapret",showZap?1:0);
            k.SetValue("DesktopFolders",folderMode?1:0);k.SetValue("GridColumns",cols);k.SetValue("GridAccent",folderColor);
        }
        if(!folderMode)DisableFolders();
        CheckStatus();Tick();
    }
    static bool ValidFile(string file,bool vpn){
        if(!File.Exists(file) || !Path.IsPathRooted(file))return false;
        string name=Path.GetFileName(file),dir=Path.GetDirectoryName(file);
        if(vpn)return String.Equals(name,"Happ.exe",StringComparison.OrdinalIgnoreCase);
        return name.StartsWith("general",StringComparison.OrdinalIgnoreCase) && name.EndsWith(".bat",StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(dir,"service.bat")) &&
            (File.Exists(Path.Combine(dir,@"bin\winws.exe")) || File.Exists(Path.Combine(dir,@"bin\winws2.exe")));
    }
    static bool Running(string name,string path){
        bool running=false;
        foreach(var p in Process.GetProcessesByName(name))using(p){
            try{if(path==null || String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))running=true;}catch(Exception){}
        }
        return running;
    }
    sealed class LinkStatus {
        public bool vpnReady,zapReady,vpnActive,zapActive;
        public string title="";
        public int generation;
    }
    int statusGeneration;
    bool checking;
    volatile LinkStatus completed;
    static LinkStatus ReadLinks(string vpn,string strategy,int generation){
        var info=new LinkStatus{generation=generation};
        try{
            info.vpnReady=ValidFile(vpn,true);info.zapReady=ValidFile(strategy,false);
            info.vpnActive=info.vpnReady && Running("xray",Path.Combine(Path.GetDirectoryName(vpn),@"core\xray.exe"));
            info.zapActive=CurrentZap(strategy,out info.title);
        }catch(Exception){}
        return info;
    }
    void ApplyLinks(LinkStatus info){
        if(info.generation!=statusGeneration)return;
        happReady=info.vpnReady;zapReady=info.zapReady;
        vpnRunning=info.vpnActive;zapRunning=info.zapActive;zapTitle=info.title;
        if(zapWait.IsRunning && zapRunning!=stopping)zapWait.Reset();
        quick.RefreshState();
    }
    // Explicit actions need fresh values. Periodic checks never block painting.
    void CheckStatus(){
        statusClock.Restart();
        ApplyLinks(ReadLinks(happ,zap,++statusGeneration));
    }
    void PollLinks(){
        var info=completed;
        if(info!=null){completed=null;checking=false;ApplyLinks(info);}
        if(checking || statusClock.ElapsedMilliseconds<(ZapBusy?400:2400))return;
        if(!showVPN && !showZap && (panel==null || !panel.Visible))return;
        string vpn=happ,strategy=zap;
        int generation=++statusGeneration;
        checking=true;statusClock.Restart();
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{completed=ReadLinks(vpn,strategy,generation);});
    }
    void ExtrasTick(){
        if(paused)return;
        PollLinks();
        WatchDesktop();
    }
    void StopExtras(){DisableFolders();if(folderDispatch!=null)folderDispatch.Dispose();quick.Dispose();}
    void OpenZapFolder(){
        string dir=Path.GetDirectoryName(zap);
        if(Directory.Exists(dir))Launch(dir,"",false);
        else MessageBox.Show("Сначала выберите стратегию в папке Flowseal.",NameApp);
    }
    static string ClientMessage(string message){return System.Text.RegularExpressions.Regex.Replace(message,@"(?i)\bhapp(?:\.exe)?\b","VPN-клиент");}
    static void Launch(string file,string args,bool admin){
        try{
            var info=new ProcessStartInfo(file,args){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)};
            if(admin)info.Verb="runas";
            using(Process.Start(info)){}
        }catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode!=1223)MessageBox.Show(ClientMessage(e.Message),NameApp);}
        catch(Exception e){MessageBox.Show(ClientMessage(e.Message),NameApp);}
    }
    void Connect(bool vpn){
        CheckStatus();
        if(vpn?!happReady:!zapReady){Go(vpn?2:3);return;}
        if(vpn && vpnMode==3){Go(2);return;}
        if(vpn && vpnMode==2){HappCommand(happ,"happ://open");return;}
        if(vpn)QuickVpn();
        else ToggleZap();
    }
    sealed class QuickLinks:Form {
        readonly Island app;
        readonly ToolTip tip=new ToolTip{ShowAlways=true,InitialDelay=350};
        int hover=-1;
        double latch,initial,target;
        readonly Stopwatch time=new Stopwatch();
        readonly Timer animate=new Timer{Interval=15};
        string desc;
        readonly Stopwatch sinceClick=new Stopwatch();
        public QuickLinks(Island owner){
            app=owner;Text="WinTool • Подключения";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;DoubleBuffered=true;Cursor=Cursors.Hand;
            animate.Tick+=delegate{
                double t=Math.Min(1,time.Elapsed.TotalMilliseconds/255);
                latch=initial+(target-initial)*t*t*(3-2*t);
                if(t>=1)animate.Stop();Invalidate();
            };
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            if(m.Msg==0x201 || m.Msg==0x204){
                Press((short)(m.LParam.ToInt64()&65535),m.Msg==0x204);
                m.Result=zero;return;
            }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing){if(disposing){tip.Dispose();animate.Dispose();}base.Dispose(disposing);}
        public void RefreshState(){
            string a=app.showVPN?"VPN  ·  "+(!app.happReady?"Настроить":new[]{"Подключить","Вкл. / выкл.","Открыть","Серверы"}[app.vpnMode])+(app.vpnRunning?"  ·  Ядро запущено":""):"";
            string b=app.showZap?"Zapret  ·  "+(!app.zapReady?"Настроить":app.zapRunning?"Выключить":Path.GetFileName(app.zap)):"";
            string s=(a+"\n"+b).Trim()+"\nПравая кнопка — настройки";
            double next=app.zapRunning?1:0;
            if(desc==null)latch=target=next;
            else if(target!=next){initial=latch;target=next;time.Restart();animate.Start();}
            if(s==desc)return;
            desc=s;tip.SetToolTip(this,s);AccessibleName=s;Invalidate();
        }
        int Count{get{return (app.showVPN?1:0)+(app.showZap?1:0);}}
        public int RequiredWidth(int d){return Count==0?0:Count*(d+14+Math.Max(0,app.iconScale-100)*d/125)+8;}
        public void Place(Rectangle bar,int right){
            int d=bar.Height,w=RequiredWidth(d);
            if(Count==0){Hide();return;}
            if(right-w<bar.Left){
                int available=right-bar.Left;
                if(available>=Count*d)w=available;
                else{
                    // A long row of application icons leaves no slot on the bar.
                    right=bar.Left+w;
                    bar.Y=bar.Top>Screen.FromRectangle(bar).Bounds.Top?bar.Top-d-4:bar.Bottom+4;
                }
            }
            var r=new Rectangle(right-w,bar.Top,w,d);
            var col=app.background && app.alpha>0?app.colors[app.tint]:C(0x1c2533);
            if(BackColor!=col)BackColor=col;
            double opacity=Math.Max(0.65,app.background?app.alpha/100.0:0);
            if(Math.Abs(Opacity-opacity)>.001)Opacity=opacity;
            if(Bounds!=r || !Visible){
                Bounds=r;ShapeIsland(this,d);
                if(!Visible)Show();Invalidate();
            }
        }
        int Slot(int x){return Count==2 && x>=Width/2?1:0;}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int i=Slot(e.X);if(i!=hover){hover=i;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
#if WINTOOL_TEST
        public int vpnPresses,zapPresses;
#endif
        public void Press(int x,bool settings){
            if(!Visible || app.paused || app.fullScreen || x<0 || x>=Width || Count==0)return;
            bool vpn=app.showVPN && Slot(x)==0;
            if(!settings && sinceClick.IsRunning && sinceClick.ElapsedMilliseconds<350 && vpn==lastVpn)return;
            lastVpn=vpn;sinceClick.Restart();
            // Resolve the slot before Start dismisses and the game takes focus.
            BeginInvoke((Action)delegate{
                if(IsDisposed || app.paused)return;
#if WINTOOL_TEST
                if(vpn)vpnPresses++;else zapPresses++;
#else
                if(settings)app.Go(vpn?2:3);else app.Connect(vpn);
#endif
            });
        }
        bool lastVpn;
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;int d=Height;
            var ink=BackColor.GetBrightness()>.65?C(0x182337):Color.White;
            Outline(g,this,d,C(0x46505f));
            if(Count==2)using(var pen=new Pen(Color.FromArgb(65,ink)))g.DrawLine(pen,Width/2,d/4,Width/2,3*d/4);
            for(int i=0;i<Count;i++){
                bool vpn=app.showVPN && i==0,live=vpn?app.vpnRunning:app.zapRunning;
                int w=Width/Count,x=i*w;
                if(i==hover)Fill(g,new Rectangle(x+3,4,w-6,d-8),d/2,Color.FromArgb(36,ink));
                var accent=ink==Color.White?C(0x73ffcf):C(0x00634b);
                if(vpn){
                    using(var f=new Font("Segoe UI",Math.Max(9,d*.36f*app.iconScale/100f),FontStyle.Bold,GraphicsUnit.Pixel))
                        TextRenderer.DrawText(g,"VPN",f,new Rectangle(x,0,w,d-3),ink,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                    Fill(g,new Rectangle(x+w/2-9,d-9,18,3),2,live?accent:C(0x8293a8));
                }else DrawLock(g,x+w/2-1,d/2,Math.Min(d*14/10,d*app.iconScale/100),latch,live?accent:ink);
            }
        }
    }
    static IntPtr DesktopList(){
        var view=Child(Child(zero,"Progman"),"SHELLDLL_DefView");
        if(view==zero)for(var worker=Child(zero,"WorkerW");worker!=zero;worker=FindWindowEx(zero,worker,"WorkerW",null)){
            view=Child(worker,"SHELLDLL_DefView");if(view!=zero)break;
        }
        return view==zero?zero:Child(view,"SysListView32");
    }
    sealed class LinkSpot{public Rectangle bounds;public string path;}
    static List<LinkSpot> FolderLocations(IntPtr list){
        var spots=new List<LinkSpot>();
        if(list==zero || !IsWindowVisible(list))return spots;
        var dirs=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)}){
            try{foreach(string dir in System.IO.Directory.GetDirectories(root))dirs[System.IO.Path.GetFileName(dir)]=dir;}catch(Exception){}
        }
        Guid guid=typeof(IAccessible).GUID;IAccessible a;
        if(AccessibleObjectFromWindow(list,0xfffffffc,ref guid,out a)!=0 || a==null)return spots;
        try{
            int count=a.accChildCount;if(count<1 || count>4000)return spots;
            object[] items=new object[count];int got;
            AccessibleChildren(a,0,count,items,out got);
            for(int i=0;i<got;i++){
                var child=items[i] as IAccessible;
                try{
                    var obj=child??a;object id=child==null?items[i]:0;
                    if(Convert.ToInt32(obj.get_accRole(id))!=34)continue;
                    string path,name=obj.get_accName(id);
                    if(String.IsNullOrEmpty(name) || !dirs.TryGetValue(name,out path))continue;
                    int x,y,w,h;obj.accLocation(out x,out y,out w,out h,id);
                    if(w>0 && h>0 && w<600 && h<600)spots.Add(new LinkSpot{bounds=new Rectangle(x,y,w,h),path=path});
                }catch(Exception){}finally{if(child!=null && Marshal.IsComObject(child))Marshal.ReleaseComObject(child);}
            }
        }finally{Marshal.ReleaseComObject(a);}
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicates=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var spot in spots)if(!seen.Add(spot.path))duplicates.Add(spot.path);
        spots.RemoveAll(delegate(LinkSpot spot){return duplicates.Contains(spot.path);});
        return spots;
    }
    delegate IntPtr MouseProc(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type,MouseProc cb,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle,int code,IntPtr message,IntPtr data);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    IntPtr desktop,mouseHook;
    MouseProc mouseProc;
    List<LinkSpot> spots=new List<LinkSpot>();
    readonly Stopwatch scan=new Stopwatch();
    uint firstTime;
    int folderGeneration;
    // Keep a stable UI handle even if the last popup was closed or the taskbar is hidden.
    Control folderDispatch;
    Control FolderDispatch{
        get{
            if(folderDispatch==null){
                folderDispatch=new Control();
                folderDispatch.CreateControl();
            }
            return folderDispatch;
        }
    }
    bool readingDesktop;
    Point firstPoint;
    string firstPath,pendingPath;
    FolderPopup folder;
    LinkSpot HitFolder(Point p){
        if(desktop!=zero && WindowFromPoint(p)==desktop)
            foreach(var spot in spots)if(spot.bounds.Contains(p))return spot;
        return null;
    }
    void RefreshFolders(){
        if(readingDesktop || desktop==zero)return;
        readingDesktop=true;
        var list=desktop;
        var dispatch=FolderDispatch;
        int generation=folderGeneration;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            List<LinkSpot> found=null;
            try{found=FolderLocations(list);}catch(Exception){}
            try{dispatch.BeginInvoke((Action)delegate{
                readingDesktop=false;
                if(list!=desktop || generation!=folderGeneration || paused || !folderMode)return;
                if(found==null)return;
                spots=found;scan.Restart();
            });}catch(InvalidOperationException){}
        });
    }
    bool chipDown;
    int quickRelease;
    bool QuickUnderShell(Point p){
        if(!shellOpen || fullScreen || !quick.Visible || !quick.Bounds.Contains(p))return false;
        Point local=quick.PointToClient(p);
        if(quick.Region!=null && !quick.Region.IsVisible(local))return false;
        var hit=WindowFromPoint(p);
        var root=GetAncestor(hit,2);
        return hit==quick.Handle || root==current || root==focus;
    }
    bool NeedsChip(Point p){
        if(!chip.Visible || !groupTray || !chip.Bounds.Contains(p))return false;
        var hit=WindowFromPoint(p);
        return hit!=chip.Handle && (GetAncestor(hit,2)==current || (shellOpen && GetAncestor(hit,2)==focus));
    }
    void WatchDesktop(){
        Point cursor=Control.MousePosition;
        bool shell=quickRelease!=0 || chipDown || (shellOpen && quick.Visible) ||
            (chip.Visible && groupTray && (shellOpen || NeedsChip(cursor)));
        if(folderMode && (desktop==zero || !IsWindow(desktop))){
            desktop=DesktopList();scan.Reset();spots.Clear();firstPath=pendingPath=null;
        }
        // Keep listening across popup deactivation, including the first click back on the desktop.
        bool watch=folderMode && desktop!=zero && (!fullScreen || folder!=null || WindowFromPoint(cursor)==desktop);
        if(shell || watch || pendingPath!=null){
            if(mouseHook==zero)mouseHook=SetWindowsHookEx(14,mouseProc,GetModuleHandle(null),0);
        }else if(mouseHook!=zero)DropHook();
        if(pendingPath!=null && unchecked((uint)Environment.TickCount-firstTime)>2000)pendingPath=firstPath=null;
        if(!watch || readingDesktop)return;
        if(!scan.IsRunning || (scan.ElapsedMilliseconds>1300 && WindowFromPoint(cursor)==desktop))
            RefreshFolders();
    }
    void DropHook(){
        chipDown=false;quickRelease=0;
        if(mouseHook!=zero){UnhookWindowsHookEx(mouseHook);mouseHook=zero;}
        firstPath=pendingPath=null;
    }
    void DisableFolders(){
        DropHook();folderGeneration++;scan.Reset();spots.Clear();
        if(folder!=null && !folder.IsDisposed)folder.Close();
    }
    IntPtr FolderClick(int code,IntPtr msg,IntPtr data){
        if(code==0 && !paused){
            int button=msg.ToInt32();
            if(quickRelease!=0 && button==quickRelease){quickRelease=0;return new IntPtr(1);}
            if(shellOpen && (button==0x201 || button==0x204)){
                var at=new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
                if(QuickUnderShell(at)){
                    quickRelease=button+1;
                    quick.Press(at.X-quick.Left,button==0x204);
                    return new IntPtr(1);
                }
            }
        }
        if(code==0 && !paused && (msg.ToInt32()==0x201 || msg.ToInt32()==0x202)){
            if(msg.ToInt32()==0x202 && chipDown){chipDown=false;return new IntPtr(1);}
            if(msg.ToInt32()==0x201 && NeedsChip(new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4)))){
                chipDown=true;chip.BeginInvoke(new Action(ToggleTray));return new IntPtr(1);
            }
        }
        if(code==0 && !paused && folderMode && (msg.ToInt32()==0x201 || msg.ToInt32()==0x202)){
            try{
                Point p=new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
                uint time=unchecked((uint)Marshal.ReadInt32(data,16));
                if(FolderButton(msg.ToInt32()==0x201,p,HitFolder(p),time,Control.ModifierKeys))
                    return new IntPtr(1);
            }catch(Exception){firstPath=pendingPath=null;}
        }
        return CallNextHookEx(mouseHook,code,msg,data);
    }
    bool FolderButton(bool down,Point p,LinkSpot hit,uint time,Keys modifiers){
        if(!down){
            if(pendingPath==null){
                if(hit==null || hit.path!=firstPath)firstPath=null;
                return false;
            }
            string path=pendingPath;pendingPath=firstPath=null;
            if(hit!=null && hit.path==path){
                int request=++openRequest;
                int generation=folderGeneration;
                // Post after button-up, without waiting for the taskbar polling timer.
                FolderDispatch.BeginInvoke((Action)delegate{
                    if(request==openRequest && generation==folderGeneration)ShowFolder(path,p);
                });
            }
            return true;
        }
        pendingPath=null;
        if(hit==null || modifiers!=Keys.None){firstPath=null;return false;}
        Size size=SystemInformation.DoubleClickSize;
        if(firstPath==hit.path && unchecked(time-firstTime)<=SystemInformation.DoubleClickTime &&
           Math.Abs(firstPoint.X-p.X)<=size.Width/2 && Math.Abs(firstPoint.Y-p.Y)<=size.Height/2){
            pendingPath=hit.path;return true;
        }
        firstPath=hit.path;firstPoint=p;firstTime=time;
        return false;
    }
    int openRequest;
    void ShowFolder(string path,Point p){
        if(!folderMode || paused || !Directory.Exists(path))return;
        if(folder!=null && !folder.IsDisposed)folder.Close();
        var popup=new FolderPopup(path,p,cols,folderColor,folderTheme,folderScale);
        folder=popup;
        popup.FormClosed+=delegate{if(folder==popup)folder=null;};
        popup.Show();
        if(!popup.IsDisposed){popup.Activate();if(!popup.IsDisposed)SetForegroundWindow(popup.Handle);}
    }

    sealed class FolderPopup:Form{
        string dir,title;
        readonly int cols,color;
        Point position;
        readonly List<string> files=new List<string>();
        readonly Dictionary<string,Icon> icons=new Dictionary<string,Icon>();
        int page,hover=-1;
        string error;
        const int header=54;
        readonly int cell,iconSize;
        int perPage{get{return cols*3;}}
        int pageCount{get{return Math.Max(1,(files.Count+perPage-1)/perPage);}}
        readonly System.Windows.Forms.Timer anim=new System.Windows.Forms.Timer{Interval=15};
        readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
        public FolderPopup(string path,Point at,int columns,int accent,int theme=0,int scale=100){
            iconSize=32*scale/100;cell=88+iconSize-32;
            cols=columns;color=accent;dir=path;title=Path.GetFileName(dir);
            Text="WinTool • Папка";ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;DoubleBuffered=true;BackColor=surfaces[theme];Cursor=Cursors.Hand;
            Reload();position=at;Shape(Full);
            SetStyle(ControlStyles.ResizeRedraw,true);
            // Keep the native client size and the painted grid identical throughout opening.
            if(Object.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\"+prefs,"ReduceMotion",0),0)){
                Opacity=.65;
                anim.Tick+=delegate{
                    double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/150);
                    Opacity=1-.35*(1-t)*(1-t);
                    if(t>=1)anim.Stop();
                };
                Shown+=delegate{if(!IsDisposed){clock.Restart();anim.Start();}};
            }
            Load+=delegate{LoadIcons();};
            bool closing=false;
            FormClosing+=delegate{closing=true;};
            Deactivate+=delegate{
                if(!closing && !IsDisposed && Visible && IsHandleCreated)
                    BeginInvoke((Action)delegate{if(!closing && !IsDisposed && Visible && !ContainsFocus)Close();});
            };
            KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();if(e.KeyCode==Keys.PageDown)Turn(1);if(e.KeyCode==Keys.PageUp)Turn(-1);};
        }
        protected override void Dispose(bool disposing){if(disposing){anim.Dispose();ClearIcons();}base.Dispose(disposing);}
        volatile int iconGeneration;
        readonly Dictionary<string,Icon> readyIcons=new Dictionary<string,Icon>();
        void ClearIcons(){
            lock(readyIcons){
                iconGeneration++;
                foreach(var icon in readyIcons.Values)icon.Dispose();
                readyIcons.Clear();
            }
            foreach(var icon in icons.Values)icon.Dispose();
            icons.Clear();
        }
        void ApplyIcons(){
            lock(readyIcons){
                if(readyIcons.Count==0)return;
                foreach(var pair in readyIcons)icons[pair.Key]=pair.Value;
                readyIcons.Clear();
            }
            Invalidate();
        }
#if WINTOOL_TEST
        public bool IconsReady{get{return icons.Count==Math.Min(perPage,files.Count-page*perPage);}}
        public void TestTurn(int delta){Turn(delta);}
#endif
        void Reload(){
            ClearIcons();error=null;files.Clear();
            try{
                foreach(var path in Directory.EnumerateFileSystemEntries(dir)){
                    try{if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System))==0)files.Add(path);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                files.Sort(StringComparer.CurrentCultureIgnoreCase);
            }catch(Exception){error="Нет доступа к папке";}
            page=Math.Min(page,pageCount-1);
        }
        int Full{get{return header+Math.Max(1,Math.Min(3,(files.Count+cols-1)/cols))*cell+40;}}
        void Shape(int h){
            var ar=Screen.FromPoint(position).WorkingArea;
            int w=cols*cell+22;
            Bounds=new Rectangle(Math.Max(ar.Left,Math.Min(position.X-w/2,ar.Right-w)),Math.Max(ar.Top,Math.Min(position.Y-24,ar.Bottom-h)),w,h);
            ShapeIsland(this,44);Invalidate();
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct ShellInfo{
            public IntPtr icon;public int index;public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string display;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attr,out ShellInfo info,uint size,uint flags);
        void LoadIcons(){
            int start=page*perPage;
            if(start>=files.Count)return;
            var paths=files.GetRange(start,Math.Min(perPage,files.Count-start));
            int request=iconGeneration;
            // Shell extensions for shortcuts and custom icons can require an STA.
            var worker=new System.Threading.Thread(new System.Threading.ThreadStart(delegate{
                foreach(var path in paths){
                    if(request!=iconGeneration)return;
                    Icon icon=null;
                    try{
                        ShellInfo si;
                        SHGetFileInfo(path,0,out si,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x100);
                        if(si.icon!=zero){
                            try{icon=(Icon)Icon.FromHandle(si.icon).Clone();}finally{DestroyIcon(si.icon);}
                        }
                    }catch(Exception){}
                    if(icon==null)try{
                        icon=Icon.ExtractAssociatedIcon(path);
                    }catch(Exception){}
                    if(icon==null)continue;
                    lock(readyIcons){
                        if(request!=iconGeneration){icon.Dispose();return;}
                        readyIcons[path]=icon;
                    }
                    try{BeginInvoke((Action)ApplyIcons);}catch(InvalidOperationException){return;}
                }
            }));
            worker.IsBackground=true;
            worker.SetApartmentState(System.Threading.ApartmentState.STA);
            worker.Start();
        }
        int IndexAt(Point p){
            if(p.X<11 || p.X>=Width-11 || p.Y<header || p.Y>=Height-40)return -1;
            int i=page*perPage+(p.X-11)/cell+cols*((p.Y-header)/cell);return i<files.Count?i:-1;
        }
        void Turn(int n){int next=Math.Min(pageCount-1,Math.Max(0,page+n));if(page==next)return;page=next;ClearIcons();hover=-1;LoadIcons();Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){Turn(e.Delta>0?-1:1);}
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);int next=IndexAt(e.Location);
            if(hover!=next){hover=next;Invalidate();}
        }
        protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(e.Button!=MouseButtons.Left)return;
            if(e.Y<header){if(e.X>Width-52)Close();return;}
            int i=IndexAt(e.Location);string path=null;
            if(i>=0)path=files[i];
            else if(e.Y>=Height-40){
                if(e.X>Width-46)Turn(1);else if(e.X>Width-92)Turn(-1);
                else if(e.X<Width-136)path=dir;
            }
            if(path!=null){Close();Island.Launch(path,"",false);}
        }
        protected override void OnPaint(PaintEventArgs e){

            PaintGrid(e.Graphics);
        }
        void PaintGrid(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var accent=accents[color];
            using(var grad=new LinearGradientBrush(ClientRectangle,Color.FromArgb(35,accent),Color.FromArgb(2,accent),15f))g.FillRectangle(grad,ClientRectangle);
            Outline(g,this,44,Color.FromArgb(68,accent));
            FolderMark(g,20,19,22,accent);
            Txt(g,title,new Rectangle(53,0,Width-108,header),16,Color.White,true);
            Txt(g,"\uE8BB",new Rectangle(Width-48,0,38,header),15,accent,false,1,"Segoe MDL2 Assets");
            if(Height<=header)return;
            for(int i=page*perPage;i<Math.Min(files.Count,(page+1)*perPage);i++){
                int x=11+i%cols*cell,y=header+(i%perPage)/cols*cell;
                if(i==hover)Fill(g,new Rectangle(x+1,y+1,cell-2,cell-2),12,Color.FromArgb(32,accent));
                Icon icon;
                if(!icons.TryGetValue(files[i],out icon))icon=SystemIcons.Application;
                g.DrawIcon(icon,new Rectangle(x+(cell-iconSize)/2,y+9,iconSize,iconSize));
                string name=Path.GetFileName(files[i]);if(name.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))name=Path.GetFileNameWithoutExtension(name);
                Txt(g,name,new Rectangle(x+3,y+11+iconSize,cell-6,32),12,Color.White,false,1);
            }
            if(files.Count==0)Txt(g,error??"Папка пуста",new Rectangle(0,header,Width,cell),14,accent,false,1);
            int y0=Full-40;
            Txt(g,"Открыть в Проводнике",new Rectangle(18,y0,Width-140,34),12,accent);
            Txt(g,(page+1)+" / "+pageCount,new Rectangle(Width-136,y0,50,34),12,Color.White,false,1);
            Txt(g,"‹       ›",new Rectangle(Width-88,y0,80,30),22,Color.White,false,1);
        }
    }

}
