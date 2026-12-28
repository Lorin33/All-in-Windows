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
        if(!folderMode)DisableFolders();else RefreshBadges();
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
    static void DrawHammer(Graphics g,int x,int y,int size,Color ink){
        var state=g.Save();
        g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);g.RotateTransform(42);
        using(var b=new SolidBrush(ink)){
            g.FillRectangle(b,-2,-2,4,14);
            Fill(g,new Rectangle(-10,-10,20,9),2,ink);
        }
        g.Restore(state);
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
            string s=(a+"\n"+b).Trim()+"\nКиянка — открыть WinTool\nПравая кнопка — настройки";
            double next=app.zapRunning?1:0;
            if(desc==null)latch=target=next;
            else if(target!=next){initial=latch;target=next;time.Restart();animate.Start();}
            if(s==desc)return;
            desc=s;tip.SetToolTip(this,s);AccessibleName=s;Invalidate();
        }
        int Count{get{return 1+(app.showVPN?1:0)+(app.showZap?1:0);}}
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
        int Slot(int x){return Math.Min(Count-1,Math.Max(0,x)*Count/Math.Max(1,Width));}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int i=Slot(e.X);if(i!=hover){hover=i;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
#if WINTOOL_TEST
        public int vpnPresses,zapPresses,toolPresses;
#endif
        public void Press(int x,bool settings){
            if(!Visible || app.paused || app.fullScreen || x<0 || x>=Width || Count==0)return;
            int slot=Slot(x);
            if(slot==Count-1){
                BeginInvoke((Action)delegate{
                    if(IsDisposed || app.paused)return;
#if WINTOOL_TEST
                    toolPresses++;
#else
                    app.Settings();
#endif
                });
                return;
            }
            bool vpn=app.showVPN && slot==0;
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
            using(var pen=new Pen(Color.FromArgb(65,ink)))for(int j=1;j<Count;j++)g.DrawLine(pen,j*Width/Count,d/4,j*Width/Count,3*d/4);
            for(int i=0;i<Count;i++){
                bool vpn=app.showVPN && i==0,live=vpn?app.vpnRunning:app.zapRunning;
                int w=Width/Count,x=i*w;
                if(i==hover)Fill(g,new Rectangle(x+3,4,w-6,d-8),d/2,Color.FromArgb(36,ink));
                var accent=ink==Color.White?C(0x73ffcf):C(0x00634b);
                if(i==Count-1){DrawHammer(g,x+w/2,d/2,Math.Min(d-5,d*app.iconScale/155),ink);continue;}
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
    static void FolderArt(Graphics g,int x,int y,int size,Color ink){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(x-size*.5f,y-size*.355f);
        g.ScaleTransform(size/42f,size/42f);
        using(var path=new GraphicsPath())
        using(var paint=new SolidBrush(ink)){
            path.AddArc(0,0,3,3,180,90);
            path.AddLine(16,0,22,6);
            path.AddArc(39,6,3,3,270,90);
            path.AddArc(39,27,3,3,0,90);
            path.AddArc(0,27,3,3,90,90);
            path.CloseFigure();g.FillPath(paint,path);
        }
        g.Restore(state);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(int change,uint flags,[MarshalAs(UnmanagedType.LPWStr)] string path,IntPtr other);
    static string IconRoot{
        get{
#if WINTOOL_TEST
            return Path.Combine(Directory.GetCurrentDirectory(),"TestIcons");
#else
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"WinTool\FolderIcons");
#endif
        }
    }
    static string FolderIcon(int color,int scale){
        string path=Path.Combine(IconRoot,String.Format("folder-solid-{0}-{1}.ico",color,scale));
        if(File.Exists(path))return path;
        Directory.CreateDirectory(IconRoot);
        var images=new List<byte[]>();
        int[] sizes={16,24,32,48,64,96,128,256};
        foreach(int n in sizes){
            using(var bitmap=new Bitmap(n,n))
            using(var g=Graphics.FromImage(bitmap))
            using(var ms=new MemoryStream()){
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int w=(int)Math.Round(n*(.38+.0032*scale));
                FolderArt(g,n/2,n/2,w,accents[color]);
                bitmap.Save(ms,System.Drawing.Imaging.ImageFormat.Png);images.Add(ms.ToArray());
            }
        }
        using(var file=new BinaryWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
            file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
            int pos=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                int n=sizes[i]%256;
                file.Write((byte)n);file.Write((byte)n);file.Write((short)0);
                file.Write((short)1);file.Write((short)32);file.Write(images[i].Length);file.Write(pos);
                pos+=images[i].Length;
            }
            foreach(var bytes in images)file.Write(bytes);
        }
        return path;
    }
    static string FolderConfig(string icon,bool wasReadOnly){
        return "[.ShellClassInfo]\r\nIconResource="+icon+",0\r\n;WinTool.Folder.v1="+(wasReadOnly?"1":"0")+"\r\n";
    }
    static bool ConfigureFolder(string dir,string icon){
        if(!PlainDirectory(dir))return false;
        string ini=Path.Combine(dir,"desktop.ini");
        var attributes=File.GetAttributes(dir);
        bool readOnly=(attributes&FileAttributes.ReadOnly)!=0;
        if(File.Exists(ini)){
            var info=new FileInfo(ini);
            if(info.Length>4096 || (info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            string data=File.ReadAllText(ini);
            string start="[.ShellClassInfo]\r\nIconResource="+IconRoot+@"\folder-";
            if(!data.StartsWith(start,StringComparison.Ordinal))return false;
            int end=data.IndexOf(",0\r\n",start.Length,StringComparison.Ordinal);
            if(end<0)return false;
            string old=data.Substring(data.IndexOf("IconResource=",StringComparison.Ordinal)+13);
            old=old.Substring(0,old.IndexOf(",0\r\n",StringComparison.Ordinal));
            readOnly=data==FolderConfig(old,true);
            if(!readOnly && data!=FolderConfig(old,false))return false;
            if(old==icon)return false;
            File.Delete(ini);
        }else if(icon==null)return false;
        if(icon!=null){
            using(var file=new FileStream(ini,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(file,System.Text.Encoding.Unicode))writer.Write(FolderConfig(icon,readOnly));
            File.SetAttributes(ini,FileAttributes.Hidden|FileAttributes.System);
            File.SetAttributes(dir,attributes|FileAttributes.ReadOnly);
        }else if(!readOnly)File.SetAttributes(dir,attributes&~FileAttributes.ReadOnly);
        SHChangeNotify(0x2000,0x2005,dir,zero);
        return true;
    }
    static string UserDesktop{
        get{
#if WINTOOL_TEST
            return Path.Combine(Directory.GetCurrentDirectory(),"TestDesk");
#else
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
#endif
        }
    }
    static void ClearBadges(){
        try{
            foreach(string path in Directory.GetDirectories(UserDesktop)){
                try{ConfigureFolder(path,null);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    [ComImport,Guid("F676C15D-596A-4CE2-8234-33996F445DB1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IThumbnailCache{
        [PreserveSig] int GetThumbnail(IntPtr item,uint size,uint flags,out IntPtr bitmap,out uint result,IntPtr id);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid id,out IntPtr item);
    static void RefreshThumbnail(string dir){
        // Discard cached folder previews. WTS_E_FAILEDEXTRACTION is expected
        // when a custom icon replaces a thumbnail. Explorer then uses the ICO.
        Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        IntPtr item;
        if(SHCreateItemFromParsingName(dir,zero,ref iid,out item)!=0 || item==zero)return;
        IThumbnailCache cache=null;
        try{
            cache=(IThumbnailCache)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("50EF4544-AC9F-4A8E-B21B-8A26180DB13F")));
            foreach(uint size in new uint[]{256,96,48}){
                IntPtr bitmap;uint result;
                if(cache.GetThumbnail(item,size,4,out bitmap,out result,zero)>=0 && bitmap!=zero)Marshal.Release(bitmap);
            }
        }catch(COMException){}
        finally{
            Marshal.Release(item);
            if(cache!=null)Marshal.ReleaseComObject(cache);
        }
    }
    int folderRefreshId;
    void ScheduleFolderRefresh(){
#if !WINTOOL_TEST
        int id=System.Threading.Interlocked.Increment(ref folderRefreshId);
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            for(int pass=0;pass<2;pass++){
                System.Threading.Thread.Sleep(pass==0?180:950);
                if(id!=System.Threading.Volatile.Read(ref folderRefreshId))return;
                try{
                    foreach(var dir in Directory.GetDirectories(UserDesktop)){
                        if(id!=System.Threading.Volatile.Read(ref folderRefreshId))return;
                        try{
                            string ini=Path.Combine(dir,"desktop.ini");
                            if(!PlainDirectory(dir) || !File.Exists(ini))continue;
                            var info=new FileInfo(ini);
                            if(info.Length>4096 || (info.Attributes&FileAttributes.ReparsePoint)!=0 ||
                               !File.ReadAllText(ini).StartsWith("[.ShellClassInfo]\r\nIconResource="+IconRoot+@"\folder-",StringComparison.Ordinal))continue;
                            RefreshThumbnail(dir);
                            // Deliver attributes before requesting a fresh icon. Let Explorer
                            // finish each notification before refreshing the desktop view.
                            SHChangeNotify(0x800,0x1005,dir,zero);
                            SHChangeNotify(0x2000,0x1005,dir,zero);
                        }catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        });
#endif
    }
    // Explorer caches a folder's previous ICO independently of desktop.ini.
    // Tint only the silhouette; Explorer still handles all desktop interaction.
    sealed class FolderTint:NativeWindow,IDisposable{
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr h,IntPtr rect);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h,IntPtr rect,bool erase);
        Rectangle last;
        Color ink;
        public FolderTint(IntPtr list){
            CreateHandle(new CreateParams{Parent=list,Style=0x40000000,ExStyle=0x08080020,Caption="WinTool.FolderTint"});
            SetLayeredWindowAttributes(Handle,0,255,2);
        }
        public void Place(Rectangle box,Color color){
            if(last==box && ink==color)return;
            ink=color;
            if(last!=box){
                last=box;
                using(var path=new GraphicsPath()){
                    int w=box.Width,h=box.Height,tab=Math.Max(2,h/5);
                    path.AddPolygon(new[]{new Point(0,0),new Point(w*38/100,0),new Point(w*52/100,tab),new Point(w,tab),new Point(w,h),new Point(0,h)});
                    using(var region=new Region(path))
                    using(var g=Graphics.FromHwnd(Handle)){
                        var mask=region.GetHrgn(g);
                        if(mask!=zero && SetWindowRgn(Handle,mask,false)==0)DeleteObject(mask);
                    }
                }
                SetWindowPos(Handle,zero,box.X,box.Y,box.Width,box.Height,0x50);
            }
            InvalidateRect(Handle,zero,false);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
            if(m.Msg==0x14){m.Result=new IntPtr(1);return;}
            if(m.Msg==15){
                ValidateRect(Handle,zero);
                using(var g=Graphics.FromHwnd(Handle))g.Clear(ink);
                return;
            }
            base.WndProc(ref m);
        }
        public void Dispose(){if(Handle!=zero)DestroyHandle();}
    }
    readonly Dictionary<string,FolderTint> tints=new Dictionary<string,FolderTint>();
    void ClearTints(){
        if(tints==null)return;
        foreach(var item in tints.Values)item.Dispose();
        tints.Clear();
    }
    void TintFolders(){
        if(tints==null || desktop==zero || !IsWindowVisible(desktop) || paused || !folderMode){ClearTints();return;}
        var bounds=Rect(desktop);
        int icon=48;
        try{
            object value=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Bags\1\Desktop","IconSize",48);
            if(value is int)icon=Math.Max(16,Math.Min(256,(int)value));
        }catch(Exception){}
        var keep=new HashSet<string>();
        foreach(var spot in spots){
            if(!String.Equals(Path.GetDirectoryName(spot.path),UserDesktop,StringComparison.OrdinalIgnoreCase))continue;
            try{
                var file=new FileInfo(Path.Combine(spot.path,"desktop.ini"));
                if(!file.Exists || file.Length>4096 || (file.Attributes&FileAttributes.ReparsePoint)!=0 ||
                   !File.ReadAllText(file.FullName).StartsWith("[.ShellClassInfo]\r\nIconResource="+IconRoot+@"\folder-",StringComparison.Ordinal))continue;
                int side=Math.Min(icon,Math.Min(spot.bounds.Width-2,spot.bounds.Height-12));
                if(side<12)continue;
                int w=(int)Math.Round(side*(.38+.0032*folderScale)),h=(int)Math.Round(w*30.0/42);
                var box=new Rectangle(spot.bounds.Left-bounds.Left+(spot.bounds.Width-w)/2,spot.bounds.Top-bounds.Top+1+(side-h)/2,w,h);
                FolderTint tint;
                if(!tints.TryGetValue(spot.path,out tint) || !IsWindow(tint.Handle))
                    tints[spot.path]=tint=new FolderTint(desktop);
                tint.Place(box,accents[folderColor]);keep.Add(spot.path);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
        }
        foreach(var path in new List<string>(tints.Keys))if(!keep.Contains(path)){tints[path].Dispose();tints.Remove(path);}
    }
    void ChooseFolderColor(int color){
        folderColor=color;
        using(var key=Registry.CurrentUser.CreateSubKey(prefs))key.SetValue("GridAccent",color);
        if(!folderMode || paused)return;
        // Apply immediately even when Explorer has not supplied its accessibility list yet.
        try{
            string root=UserDesktop,icon=FolderIcon(color,folderScale);
            foreach(string path in Directory.GetDirectories(root)){
                try{
                    if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0)
                        ConfigureFolder(path,icon);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            TintFolders();ScheduleFolderRefresh();
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void RefreshBadges(){
        if(!folderMode || paused || spots==null)return;
        bool changedIcon=false;
        foreach(var spot in spots){
            if(!String.Equals(Path.GetDirectoryName(spot.path),UserDesktop,StringComparison.OrdinalIgnoreCase))continue;
            try{
                changedIcon|=ConfigureFolder(spot.path,FolderIcon(folderColor,folderScale));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        TintFolders();
        if(changedIcon)ScheduleFolderRefresh();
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
                spots=found;scan.Restart();RefreshBadges();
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
            ClearTints();desktop=DesktopList();scan.Reset();spots.Clear();firstPath=pendingPath=null;
        }
        // Keep listening across popup deactivation, including the first click back on the desktop.
        bool watch=folderMode && desktop!=zero && (!fullScreen || folder!=null || WindowFromPoint(cursor)==desktop);
        if(shell || watch || pendingPath!=null){
            if(mouseHook==zero)mouseHook=SetWindowsHookEx(14,mouseProc,GetModuleHandle(null),0);
        }else if(mouseHook!=zero)DropHook();
        if(pendingPath!=null && unchecked((uint)Environment.TickCount-firstTime)>2000)pendingPath=firstPath=null;
        if(!watch || readingDesktop)return;
        if(!scan.IsRunning || (scan.ElapsedMilliseconds>500 && WindowFromPoint(cursor)==desktop || scan.ElapsedMilliseconds>4000))
            RefreshFolders();
    }
    void DropHook(){
        chipDown=false;quickRelease=0;
        if(mouseHook!=zero){UnhookWindowsHookEx(mouseHook);mouseHook=zero;}
        firstPath=pendingPath=null;
    }
    void DisableFolders(){
        System.Threading.Interlocked.Increment(ref folderRefreshId);
        ClearTints();ClearBadges();DropHook();folderGeneration++;scan.Reset();spots.Clear();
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
