using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class Island {
    sealed partial class Home {
        const string WindowsTitle="All in Windows · WinTool", GameTitle="All in Windows · GameTool";
        readonly Rectangle brand=new Rectangle(13,11,181,64);
        readonly Timer modeTimer=new Timer{Interval=15};
        readonly Stopwatch modeClock=new Stopwatch();
        Bitmap windowsFrame,gameFrame,terrain;
        bool inGame;
        double phase;
        int marker;

        void InitMode(){
            modeTimer.Tick+=delegate{
                double step=modeClock.Elapsed.TotalMilliseconds/540;
                modeClock.Restart();
                phase+=inGame?step:-step;
                if(phase<=0 || phase>=1)FinishMode(inGame);
                else Invalidate();
            };
        }
        void FreeFrames(){
            if(windowsFrame!=null){windowsFrame.Dispose();windowsFrame=null;}
            if(gameFrame!=null){gameFrame.Dispose();gameFrame=null;}
        }
        void DisposeMode(){
            modeTimer.Dispose();FreeFrames();
            if(terrain!=null){terrain.Dispose();terrain=null;}
        }
        void FinishMode(bool game){
            modeTimer.Stop();modeClock.Reset();FreeFrames();
            inGame=game;phase=game?1:0;Text=game?GameTitle:WindowsTitle;
            hits.Clear();SyncTimers();Invalidate();
        }
        void ToggleMode(){
            // Reverse the running wipe without taking another snapshot.
            if(modeTimer.Enabled){inGame=!inGame;return;}
            popup=null;Capture=false;slide=null;dragging=scrollDrag=false;
            motion.Stop();dy=0;nav=tab;fade=1;
            if(previous!=null){previous.Dispose();previous=null;}
            if(reduced){FinishMode(!inGame);return;}
            windowsFrame=new Bitmap(vw+extraX,vh+extraY);
            using(var g=Graphics.FromImage(windowsFrame))
            using(var pe=new PaintEventArgs(g,ClientRectangle))PaintWindows(pe);
            gameFrame=new Bitmap(vw+extraX,vh+extraY);
            using(var g=Graphics.FromImage(gameFrame))PaintGame(g);
            hits.Clear();Hit(brand,ToggleMode);
            inGame=!inGame;modeTimer.Interval=quiet?30:15;
            modeClock.Restart();modeTimer.Start();SyncTimers();Invalidate();
        }
                const int vw=826,vh=622;
        bool full;
        Rectangle normal;
        float Zoom{get{return Math.Max(.1f,Math.Min(ClientSize.Width/(float)vw,ClientSize.Height/(float)vh));}}
        int extraX{get{return Math.Max(0,(int)Math.Round(ClientSize.Width/Zoom)-vw);}}
        int extraY{get{return Math.Max(0,(int)Math.Round(ClientSize.Height/Zoom)-vh);}}
        // The sidebar and title bar stay pinned. Only the body is centred.
        Point Logical(Point p){
            int x=(int)Math.Floor(p.X/Zoom),y=(int)Math.Floor(p.Y/Zoom);
            if(x<204 || y<73)return new Point(x,y);
            x-=extraX/2;y-=extraY/2;
            if(x<204 || y<73)return new Point(-1,vh+1);
            return new Point(x,y);
        }
        void FitWindow(){
            if(WindowState==FormWindowState.Minimized)return;
            if(modeTimer.Enabled)FinishMode(inGame);
            using(var path=Round(ClientRectangle,38))Region=full?null:new Region(path);
            hits.Clear();Invalidate();
        }
        void Expand(bool screen){
            if(full && screen && Bounds!=Screen.FromControl(this).Bounds)Bounds=Screen.FromControl(this).Bounds;
            else if(full){full=false;Bounds=normal;}
            else{normal=Bounds;var s=Screen.FromControl(this);full=true;Bounds=screen?s.Bounds:s.WorkingArea;}
            FitWindow();
        }
        int Edge(Point p){
            if(full)return 0;
            int x=p.X<8?1:p.X>=Width-8?2:0;
            return p.Y<8?3+x:p.Y>=Height-8?6+x:x;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessageW(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var state=g.Save();
            if(!modeTimer.Enabled && !inGame && !HideAd && navExtra==extraY && e.ClipRectangle==BannerPixels()){
                g.ScaleTransform(Zoom,Zoom);PaintBanner(g);g.Restore(state);return;
            }
            g.ScaleTransform(Zoom,Zoom);
            var clip=e.ClipRectangle;
            if(Zoom!=1 || extraX!=0 || extraY!=0)clip=new Rectangle(0,0,vw,vh);
            using(var pe=new PaintEventArgs(g,clip))PaintMode(pe);
            if(!modeTimer.Enabled && (inGame || !new Rectangle(14,427+navExtra,176,99).Contains(clip)))WindowButtons(g);
            g.Restore(state);
        }
        void PaintMode(PaintEventArgs e){
            var g=e.Graphics;
            double t=phase*phase*(3-2*phase);
            if(modeTimer.Enabled){
                g.Clear(inGame?C(0x110e14):bg);
                // Only composite the two cached views while the blade crosses the window.
                int w=windowsFrame.Width,h=windowsFrame.Height;
                g.DrawImage(windowsFrame,0,0,w,h);
                int x=(int)((w+310)*t)-50;
                var state=g.Save();
                using(var clip=new GraphicsPath()){
                    clip.AddPolygon(new[]{new Point(-300,0),new Point(x,0),new Point(x-210,h),new Point(-300,h)});
                    g.SetClip(clip,CombineMode.Intersect);
                    g.DrawImage(gameFrame,0,0,w,h);
                }
                g.Restore(state);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                state=g.Save();g.TranslateTransform(x,0);g.RotateTransform((float)(Math.Atan2(210,h)*180/Math.PI));
                using(var glow=new LinearGradientBrush(new Rectangle(-105,-1,106,h+60),Color.Transparent,Color.FromArgb(110,237,20,61),0f))
                    g.FillRectangle(glow,-104,0,104,h+50);
                using(var edge=new Pen(C(0xff8895),2))g.DrawLine(edge,0,0,0,h+50);
                g.Restore(state);
            }else if(inGame)PaintGame(g);
            else PaintWindows(e);
            if(e.ClipRectangle.IntersectsWith(brand)){PaintAvatar(g,t);PaintSwitch(g,t);}
        }
        void PaintSwitch(Graphics g,double t){
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(169,42);
            g.RotateTransform((float)(180*t));
            Color accent=Color.FromArgb(86+(int)(169*t),227-(int)(77*t),202-(int)(33*t));
            if(brand.Contains(pointer))Fill(g,new Rectangle(-19,-19,38,38),19,Color.FromArgb(32,accent));
            using(var stroke=new Pen(accent,2.6f))
            using(var brush=new SolidBrush(accent)){
                stroke.StartCap=LineCap.Round;
                for(int i=0;i<2;i++){
                    g.DrawArc(stroke,-10,-10,20,20,195,135);
                    var tip=g.Save();
                    g.RotateTransform(-30);
                    g.FillPolygon(brush,new PointF[]{new PointF(5.5f,-1),new PointF(14.5f,-1),new PointF(10,5)});
                    g.Restore(tip);
                    g.RotateTransform(180);
                }
            }
            g.Restore(state);
        }
        void PaintBrand(Graphics g,bool game){
            if(brand.Contains(pointer))Fill(g,brand,15,game?C(0x371921):C(0x242b37));
            Txt(g,"AIW",new Rectangle(66,14,132,34),24,white,true);
            Txt(g,game?"GameTool":"WinTool",
                new Rectangle(67,44,132,22),14,game?C(0xff96a9):mint);
            Hit(brand,ToggleMode);
        }
        void PaintAvatar(Graphics g,double t){
            var st=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
            var tone=Color.FromArgb(40+(int)(158*t),45-(int)(21*t),56+(int)(10*t));
            Fill(g,new Rectangle(20,21,42,42),12,tone);
            using(var p=new Pen(Color.FromArgb(68,Color.White)))
            using(var path=Round(new Rectangle(20,21,42,42),24))g.DrawPath(p,path);
            g.TranslateTransform(41,42);
            g.RotateTransform((float)(180*t-(t>=.5?180:0)));
            float scale=(float)(1+.16*Math.Sin(Math.PI*t));
            float fold=(float)Math.Min(1,Math.Abs(2*t-1)*2.8);
            g.ScaleTransform(scale*Math.Max(.025f,fold),scale);
            if(t<.5)DrawHammer(g,0,0,27,Color.White);
            else{
                g.RotateTransform(42);
                g.FillPolygon(Brushes.White,new[]{new Point(0,-18),new Point(3,-12),new Point(3,5),new Point(-3,5),new Point(-3,-12)});
                Fill(g,new Rectangle(-9,4,18,3),1,white);
                g.FillRectangle(Brushes.White,-1.5f,6,3,8);
                g.FillEllipse(Brushes.White,-3,12,6,5);
            }
            g.Restore(st);
        }

        static readonly string[] places={"Лесопилка","Переправа","Радиовышка"};
        static readonly string[] notes={"Главный ангар у северной дороги","Мост через реку между двумя берегами","Смотровая площадка над восточным склоном"};
        static readonly Point[] pins={new Point(139,113),new Point(274,248),new Point(443,146)};
        static readonly Color rose=C(0xff5774),dust=C(0xb9a6b0);
        static readonly Rectangle atlas=new Rectangle(232,87,566,390);

        void PaintGame(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(C(0x110e14));hits.Clear();
            using(var bgBrush=new LinearGradientBrush(new Rectangle(0,0,204,vh+extraY),C(0x24141e),C(0x181119),90f))
                g.FillRectangle(bgBrush,0,0,204,vh+extraY);
            PaintBrand(g,true);
            Txt(g,"МЕТКИ",new Rectangle(24,91,170,28),12,dust,true);
            for(int i=0;i<places.Length;i++){
                int j=i;bool active=marker==i;
                var r=new Rectangle(13,127+i*57,178,48);
                if(active || r.Contains(pointer))Fill(g,r,13,active?C(0x4d1829):C(0x311922));
                var ink=active?C(0xff8197):dust;
                Txt(g,"0"+(i+1),new Rectangle(24,r.Y,29,48),14,ink,true,1,"Consolas");
                Txt(g,places[i],new Rectangle(60,r.Y,131,48),15,active?white:dust,true);
                Hit(r,delegate{marker=j;});
            }
            BladeArt(g);
            var back=new Rectangle(15,527,174,44);
            Fill(g,back,12,back.Contains(pointer)?C(0x49202e):C(0x2b1c25));
            DrawHammer(g,39,549,19,white);
            Txt(g,"В WinTool",new Rectangle(59,527,88,44),15,white,true);
            Txt(g,"Esc",new Rectangle(148,527,40,44),12,dust);
            Hit(back,ToggleMode);
            Txt(g,"GameTool   /   "+RunningVersion.ToString(3),new Rectangle(21,578,170,26),13,dust);
            var content=g.Save();g.TranslateTransform(extraX/2,extraY/2);
            Txt(g,"Мини-карта",new Rectangle(232,19,265,48),28,white,true);
            Fill(g,new Rectangle(418,32,63,25),12,C(0x471727));
            Txt(g,"ДЕМО",new Rectangle(418,31,63,26),11,C(0xff91a5),true,1);
            if(terrain==null)terrain=MakeTerrain();
            var state=g.Save();
            using(var path=Round(atlas,36)){
                g.SetClip(path,CombineMode.Intersect);
                g.DrawImage(terrain,atlas);
                for(int i=0;i<pins.Length;i++)MapPin(g,i);
                g.Restore(state);
                using(var p=new Pen(C(0x59313f)))g.DrawPath(p,path);
            }
            Fill(g,new Rectangle(232,495,566,102),17,C(0x231720));
            Fill(g,new Rectangle(252,519,54,54),14,C(0x521a2b));
            Txt(g,"0"+(marker+1),new Rectangle(252,519,54,54),22,C(0xff8296),true,1,"Consolas");
            Txt(g,places[marker],new Rectangle(320,513,395,33),20,white,true);
            Txt(g,notes[marker],new Rectangle(320,546,447,29),14,dust);
            g.Restore(content);
            if(ClientSize==new Size(vw,vh))using(var border=Round(new Rectangle(1,1,vw-3,vh-3),36))
            using(var pen=new Pen(C(0x54303c)))g.DrawPath(pen,border);
        }
        static void BladeArt(Graphics g){
            var st=g.Save();g.TranslateTransform(102,404);
            for(int i=90;i>=10;i-=5){
                using(var brush=new SolidBrush(Color.FromArgb(9,229,10,49)))g.FillEllipse(brush,-i,-i,i*2,i*2);
            }
            using(var fine=new Pen(C(0x812039))){
                g.DrawEllipse(fine,-61,-61,122,122);
                g.DrawPolygon(fine,new[]{new Point(0,-85),new Point(76,0),new Point(0,85),new Point(-76,0)});
                var rng=new Random(462);
                for(int i=0;i<53;i++){
                    int x=rng.Next(-86,86),y=rng.Next(-90,108);
                    if(Math.Abs(x)>14)g.DrawLine(fine,x,y,x+1,y-2);
                }
            }
            // Faceted blade, guard and pommel.
            for(int i=0;i<2;i++){
                using(var steel=new LinearGradientBrush(new Rectangle(-10,-48,20,150),i==0?C(0xffc7c4):C(0xed4363),C(0xaa082c),90f)){
                    g.FillPolygon(steel,new[]{new Point(0,-37),new Point(12,-36),new Point(8,68),new Point(0,96)});
                    g.FillPolygon(steel,new[]{new Point(0,-33),new Point(32,-40),new Point(40,-51),new Point(38,-33),new Point(0,-21)});
                    g.FillPolygon(steel,new[]{new Point(0,-88),new Point(7,-79),new Point(4,-74),new Point(4,-35),new Point(0,-31)});
                }
                g.ScaleTransform(-1,1);
            }
            g.FillPolygon(Brushes.Crimson,new[]{new Point(0,-44),new Point(7,-34),new Point(0,-24),new Point(-7,-34)});
            g.Restore(st);
        }
        void MapPin(Graphics g,int index){
            int x=atlas.X+pins[index].X,y=atlas.Y+pins[index].Y;
            var target=new Rectangle(x-24,y-24,48,48);
            bool active=index==marker;
            var ink=active?rose:C(0xf2dde1);
            if(active || target.Contains(pointer)){
                Fill(g,new Rectangle(x-27,y-27,54,54),27,Color.FromArgb(65,ink));
                using(var p=new Pen(ink))g.DrawEllipse(p,x-26,y-26,52,52);
            }
            Fill(g,new Rectangle(x-17,y-17,34,34),17,active?C(0xd91c46):C(0x20121a));
            using(var p=new Pen(ink,1.6f))g.DrawEllipse(p,x-17,y-17,34,34);
            Txt(g,"0"+(index+1),new Rectangle(x-18,y-18,36,36),15,white,true,1,"Consolas");
            var label=new Rectangle(x-55,y+30,110,25);
            Fill(g,label,7,Color.FromArgb(226,24,13,20));
            Txt(g,places[index],label,13,active?C(0xff94a9):white,true,1);
            Action select=delegate{marker=index;};Hit(target,select);Hit(label,select);
        }
        static void Route(Graphics g,Point[] points,int width,int outline,int core){
            using(var p=new Pen(C(outline),width+3))g.DrawCurve(p,points);
            using(var p=new Pen(C(core),width))g.DrawCurve(p,points);
        }
        Bitmap MakeTerrain(){
            var bmp=new Bitmap(atlas.Width,atlas.Height);
            using(var g=Graphics.FromImage(bmp)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.Clear(C(0x30202a));
                // Fictional topography, generated once per window.
                var random=new Random(232);
                for(int n=0;n<11;n++){
                    int x=random.Next(-44,610),y=random.Next(-40,420);
                    for(int r=116;r>0;r-=9){
                        var pts=new PointF[80];
                        for(int k=0;k<pts.Length;k++){
                            double a=k*2*Math.PI/pts.Length;
                            double d=r*(1+.18*Math.Sin(3*a+n)+.065*Math.Cos(7*a+r*.019+n));
                            pts[k]=new PointF(x+(float)(d*Math.Cos(a)),y+(float)(.86*d*Math.Sin(a)));
                        }
                        using(var b=new SolidBrush(C(0x30202a+(116-r)/9*0x010101)))g.FillPolygon(b,pts);
                        using(var p=new Pen(Color.FromArgb(30,239,154,158)))g.DrawPolygon(p,pts);
                    }
                }
                for(int i=0;i<6500;i++){
                    int x=random.Next(bmp.Width),y=random.Next(bmp.Height);
                    if(Math.Sin(x*.044)+Math.Cos(y*.06)+Math.Sin((x+y)*.081)<.75)continue;
                    using(var b=new SolidBrush(Color.FromArgb(85,16,12,17)))g.FillEllipse(b,x,y,random.Next(2,7),5);
                }
                Route(g,new[]{new Point(355,-25),new Point(283,46),new Point(309,120),new Point(250,177),new Point(279,258),new Point(220,324),new Point(243,420)},27,0x684554,0x15141f);
                Route(g,new[]{new Point(-21,32),new Point(85,73),new Point(149,80),new Point(195,113),new Point(231,228),new Point(276,248),new Point(354,246),new Point(427,179),new Point(450,95),new Point(510,-20)},6,0x291e23,0x956f70);
                Route(g,new[]{new Point(-14,293),new Point(87,264),new Point(134,274),new Point(231,228)},4,0x251920,0x77535d);
                Route(g,new[]{new Point(354,246),new Point(409,303),new Point(520,305),new Point(599,374)},4,0x251920,0x77535d);
                foreach(var q in new[]{new Point(133,117),new Point(97,310),new Point(482,152),new Point(479,346)}){
                    var state=g.Save();g.TranslateTransform(q.X,q.Y);g.RotateTransform(q.Y%2==0?17:-14);
                    using(var brush=new SolidBrush(C(0x74535c)))
                    using(var p=new Pen(C(0xae8284))){
                        for(int i=-2;i<=2;i++)for(int j=-1;j<=1;j++){
                            if(random.Next(5)==0)continue;
                            var rect=new Rectangle(i*21,j*21,random.Next(9,19),random.Next(6,16));
                            g.FillRectangle(brush,rect);g.DrawRectangle(p,rect);
                        }
                    }
                    g.Restore(state);
                }
                using(var p=new Pen(Color.FromArgb(24,245,206,218))){
                    for(int i=0;i<10;i++)g.DrawLine(p,3+i*56,0,3+i*56,390);
                    for(int i=0;i<7;i++)g.DrawLine(p,0,27+i*56,566,27+i*56);
                }
                Fill(g,new Rectangle(491,19,55,55),27,Color.FromArgb(190,21,12,21));
                g.FillPolygon(Brushes.White,new[]{new Point(519,26),new Point(519,53),new Point(508,60)});
                g.FillPolygon(Brushes.Crimson,new[]{new Point(519,26),new Point(519,53),new Point(530,60)});
                Fill(g,new Rectangle(16,347,145,27),8,Color.FromArgb(206,25,14,22));
                Txt(g,"УЧЕБНЫЙ ПОЛИГОН",new Rectangle(16,347,145,27),11,white,true,1);
            }
            return bmp;
        }
    }
}
