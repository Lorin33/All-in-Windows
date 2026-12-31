using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Accessibility;
using Microsoft.Win32;
using WinTool.Core;
using WinTool.UI;

partial class Island
{
    bool showVPN,
        showZap,
        folderMode,
        vpnRunning,
        zapRunning,
        happReady,
        zapReady;
    string happ,
        zap;
    int vpnMode,
        cols,
        folderColor,
        folderTheme,
        folderScale = 100;
    QuickLinks quick;
    readonly Stopwatch statusClock = Stopwatch.StartNew();

    void InitExtras()
    {
        showVPN = Read("ShowVPN", 1, 0, 1) != 0;
        showZap = Read("ShowZapret", 1, 0, 1) != 0;
        folderMode = Read("DesktopFolders", 1, 0, 1) != 0;
        cols = Read("GridColumns", 4, 3, 6);
        folderColor = Read("GridAccent", 0, 0, 5);
        folderTheme = Read("GridTheme", 0, 0, surfaces.Length - 1);
        folderScale = Read("GridScale", 100, minScale, maxScale);
        tunnel = Read("TunnelMode", 0, 0, 2);
        vpnMode = Read("HappAction", 0, 0, 3);
        var vpn = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            @"FlyFrogLLC\Happ\Happ.exe"
        );
        var bat = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            @"Zapret\general.bat"
        );
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
        {
            happ = k.GetValue("HappPath") as string ?? vpn;
            zap = k.GetValue("ZapretStrategy") as string ?? bat;
        }
        quick = new QuickLinks(this);
        CheckStatus();
        mouseProc = FolderClick;
        if (folderMode)
            StyleLinks(false, folderColor, folderScale, null);
    }

    void SaveExtras()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
        {
            k.SetValue("GridTheme", folderTheme);
            k.SetValue("GridScale", folderScale);
            k.SetValue("TunnelMode", tunnel);
            k.SetValue("HappPath", happ);
            k.SetValue("HappAction", vpnMode);
            k.SetValue("ZapretStrategy", zap);
            k.SetValue("ShowVPN", showVPN ? 1 : 0);
            k.SetValue("ShowZapret", showZap ? 1 : 0);
            k.SetValue("DesktopFolders", folderMode ? 1 : 0);
            k.SetValue("GridColumns", cols);
            k.SetValue("GridAccent", folderColor);
        }
        if (folderMode)
        {
            RefreshBadges();
            StyleLinks(false, folderColor, folderScale, null);
        }
        CheckStatus();
        Tick();
    }

    static readonly string[] vpnNames = { "Happ", "v2rayN", "Hiddify", "Incy" };

    static int ClientId(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file ?? "");
        if (
            String.Equals(name, "IncyVPN", StringComparison.OrdinalIgnoreCase)
            || String.Equals(name, "Incy VPN", StringComparison.OrdinalIgnoreCase)
        )
            return 3;
        if (String.Equals(name, "HiddifyNext", StringComparison.OrdinalIgnoreCase))
            return 2;
        return Array.FindIndex(vpnNames, n => String.Equals(n, name, StringComparison.OrdinalIgnoreCase));
    }

    static string KnownVpn(int index)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(prefs))
        {
            var saved = k == null ? null : k.GetValue("ClientPath" + index) as string;
            if (ValidFile(saved, true) && ClientId(saved) == index)
                return saved;
        }
        string name = vpnNames[index];
        foreach (
            var root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs"
                ),
            }
        )
        {
            foreach (var dir in new[] { name, "Hiddify Next", "Incy VPN", "IncyVPN", @"FlyFrogLLC\Happ" })
            {
                string file = Path.Combine(root, dir, name + ".exe");
                if (File.Exists(file))
                    return file;
                if (index == 3 && dir.StartsWith("Incy"))
                {
                    file = Path.Combine(root, dir, dir + ".exe");
                    if (File.Exists(file))
                        return file;
                }
            }
        }
        return null;
    }

    static bool ValidFile(string file, bool vpn)
    {
        if (!File.Exists(file) || !Path.IsPathRooted(file))
            return false;
        string name = Path.GetFileName(file),
            dir = Path.GetDirectoryName(file);
        if (vpn)
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && ClientId(file) >= 0;
        return name.StartsWith("general", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(dir, "service.bat"))
            && (
                File.Exists(Path.Combine(dir, @"bin\winws.exe"))
                || File.Exists(Path.Combine(dir, @"bin\winws2.exe"))
            );
    }

    static bool Running(string name, string path)
    {
        bool running = false;
        foreach (var p in Process.GetProcessesByName(name))
            using (p)
            {
                try
                {
                    if (
                        path == null
                        || String.Equals(p.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase)
                    )
                        running = true;
                }
                catch (Exception) { }
            }
        return running;
    }

    sealed class LinkStatus
    {
        public bool vpnReady,
            zapReady,
            vpnActive,
            zapActive;
        public string title = "";
        public int generation;
    }

    int statusGeneration;
    bool checking;
    volatile LinkStatus completed;

    static LinkStatus ReadLinks(string vpn, string strategy, int generation)
    {
        var info = new LinkStatus { generation = generation };
        try
        {
            info.vpnReady = ValidFile(vpn, true);
            info.zapReady = ValidFile(strategy, false);
            info.vpnActive =
                info.vpnReady
                && (
                    ClientId(vpn) == 0
                        ? Running("xray", Path.Combine(Path.GetDirectoryName(vpn), @"core\xray.exe"))
                        : Running(Path.GetFileNameWithoutExtension(vpn), vpn)
                );
            info.zapActive = CurrentZap(strategy, out info.title);
        }
        catch (Exception) { }
        return info;
    }

    void ApplyLinks(LinkStatus info)
    {
        if (info.generation != statusGeneration)
            return;
        happReady = info.vpnReady;
        zapReady = info.zapReady;
        vpnRunning = info.vpnActive;
        zapRunning = info.zapActive;
        zapTitle = info.title;
        if (zapWait.IsRunning && zapRunning != stopping)
            zapWait.Reset();
        quick.RefreshState();
    }

    // Explicit actions need fresh values. Periodic checks never block painting.
    void CheckStatus()
    {
        statusClock.Restart();
        ApplyLinks(ReadLinks(happ, zap, ++statusGeneration));
    }

    void PollLinks()
    {
        var info = completed;
        if (info != null)
        {
            completed = null;
            checking = false;
            ApplyLinks(info);
        }
        if (checking || statusClock.ElapsedMilliseconds < (ZapBusy ? 400 : 2400))
            return;
        if (!showVPN && !showZap && (panel == null || !panel.Visible))
            return;
        string vpn = happ,
            strategy = zap;
        int generation = ++statusGeneration;
        checking = true;
        statusClock.Restart();
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                completed = ReadLinks(vpn, strategy, generation);
            }
        );
    }

    void ExtrasTick()
    {
        if (paused)
            return;
        PollLinks();
        FolderWork(Environment.TickCount);
        WatchDesktop();
    }

    void StopExtras()
    {
        DisableFolders();
        if (folderDispatch != null)
            folderDispatch.Dispose();
        quick.Dispose();
    }

    void OpenZapFolder()
    {
        string dir = Path.GetDirectoryName(zap);
        if (Directory.Exists(dir))
            Launch(dir, "", false);
        else
            MessageBox.Show("Сначала выберите стратегию в папке Flowseal.", NameApp);
    }

    static string ClientMessage(string message)
    {
        return System.Text.RegularExpressions.Regex.Replace(message, @"(?i)\bhapp(?:\.exe)?\b", "VPN-клиент");
    }

    static void Launch(string file, string args, bool admin)
    {
        try
        {
            var info = new ProcessStartInfo(file, args)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(file),
            };
            if (admin)
                info.Verb = "runas";
            using (Process.Start(info)) { }
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            if (e.NativeErrorCode != 1223)
                MessageBox.Show(ClientMessage(e.Message), NameApp);
        }
        catch (Exception e)
        {
            MessageBox.Show(ClientMessage(e.Message), NameApp);
        }
    }

    void Connect(bool vpn)
    {
        CheckStatus();
        if (vpn ? !happReady : !zapReady)
        {
            Go(vpn ? 2 : 3);
            return;
        }
        if (vpn && ClientId(happ) > 0)
        {
            Launch(happ, "", false);
            return;
        }
        if (vpn && vpnMode == 3)
        {
            Go(2);
            return;
        }
        if (vpn && vpnMode == 2)
        {
            HappCommand(happ, "happ://open");
            return;
        }
        if (vpn)
            QuickVpn();
        else
            ToggleZap();
    }

    static void DrawHammer(Graphics g, int x, int y, int size, Color ink)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(size / 24f, size / 24f);
        g.RotateTransform(42);
        using (var b = new SolidBrush(ink))
        {
            g.FillRectangle(b, -2, -2, 4, 14);
            Fill(g, new Rectangle(-10, -10, 20, 9), 2, ink);
        }
        g.Restore(state);
    }

    sealed class QuickLinks : Form
    {
        readonly Island app;
        readonly ToolTip tip = new ToolTip { ShowAlways = true, InitialDelay = 350 };
        int hover = -1;
        double latch,
            initial,
            target;
        readonly Stopwatch time = new Stopwatch();
        readonly Timer animate = new Timer { Interval = 15 };
        string desc;
        readonly Stopwatch sinceClick = new Stopwatch();

        public QuickLinks(Island owner)
        {
            app = owner;
            Text = "All in Windows • Подключения";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            animate.Tick += delegate
            {
                double t = Math.Min(1, time.Elapsed.TotalMilliseconds / 255);
                latch = initial + (target - initial) * t * t * (3 - 2 * t);
                if (t >= 1)
                    animate.Stop();
                Invalidate();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000080;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21)
            {
                m.Result = new IntPtr(3);
                return;
            }
            if (m.Msg == 0x201 || m.Msg == 0x204)
            {
                Press((short)(m.LParam.ToInt64() & 65535), m.Msg == 0x204);
                m.Result = zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tip.Dispose();
                animate.Dispose();
            }
            base.Dispose(disposing);
        }

        public void RefreshState()
        {
            string a =
                app.showVPN && ClientId(app.happ) > 0 ? "Открыть " + vpnNames[ClientId(app.happ)]
                : app.showVPN
                    ? "VPN  ·  "
                        + (
                            !app.happReady
                                ? "Настроить"
                                : new[] { "Подключить", "Вкл. / выкл.", "Открыть", "Серверы" }[app.vpnMode]
                        )
                        + (app.vpnRunning ? "  ·  Ядро запущено" : "")
                : "";
            string b = app.showZap
                ? "Zapret  ·  "
                    + (
                        !app.zapReady ? "Настроить"
                        : app.zapRunning ? "Выключить"
                        : Path.GetFileName(app.zap)
                    )
                : "";
            string s = (a + "\n" + b).Trim() + "\nКиянка — открыть All in Windows\nПравая кнопка — настройки";
            double next = app.zapRunning ? 1 : 0;
            if (desc == null)
                latch = target = next;
            else if (target != next)
            {
                initial = latch;
                target = next;
                time.Restart();
                animate.Start();
            }
            if (s == desc)
                return;
            desc = s;
            tip.SetToolTip(this, s);
            AccessibleName = s;
            Invalidate();
        }

        int Count
        {
            get { return 1 + (app.showVPN ? 1 : 0) + (app.showZap ? 1 : 0); }
        }

        public int MinimumSlot(int d)
        {
            return Count * Math.Max(30, d * 4 / 5);
        }

        public int RequiredWidth(int d)
        {
            return Count == 0 ? 0 : Count * (d + 14 + Math.Max(0, app.iconScale - 100) * d / 125) + 8;
        }

        public void Place(Rectangle bar, int right)
        {
            int d = bar.Height,
                w = RequiredWidth(d);
            if (Count == 0)
            {
                Hide();
                return;
            }
            if (right - w < bar.Left)
            {
                int available = right - bar.Left;
                if (available >= MinimumSlot(d))
                    w = available;
                else
                {
                    // A long row of application icons leaves no slot on the bar.
                    right = bar.Left + w;
                    bar.Y = bar.Top > Screen.FromRectangle(bar).Bounds.Top ? bar.Top - d - 4 : bar.Bottom + 4;
                }
            }
            var r = new Rectangle(right - w, bar.Top, w, d);
            var col = app.background && app.alpha > 0 ? app.colors[app.tint] : C(0x1c2533);
            if (BackColor != col)
                BackColor = col;
            double opacity = Math.Max(0.65, app.background ? app.alpha / 100.0 : 0);
            if (Math.Abs(Opacity - opacity) > .001)
                Opacity = opacity;
            if (Bounds != r || !Visible)
            {
                Bounds = r;
                ShapeIsland(this, d);
                if (!Visible)
                    Show();
                Invalidate();
            }
        }

        int Slot(int x)
        {
            return Math.Min(Count - 1, Math.Max(0, x) * Count / Math.Max(1, Width));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = Slot(e.X);
            if (i != hover)
            {
                hover = i;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1;
            Invalidate();
        }

#if WINTOOL_TEST
        public int vpnPresses,
            zapPresses,
            toolPresses;
#endif

        public void Press(int x, bool settings)
        {
            if (!Visible || app.paused || app.fullScreen || x < 0 || x >= Width || Count == 0)
                return;
            int slot = Slot(x);
            if (slot == Count - 1)
            {
                BeginInvoke(
                    (Action)
                        delegate
                        {
                            if (IsDisposed || app.paused)
                                return;
#if WINTOOL_TEST
                            toolPresses++;
#else
                            app.Settings();
#endif
                        }
                );
                return;
            }
            bool vpn = app.showVPN && slot == 0;
            if (!settings && sinceClick.IsRunning && sinceClick.ElapsedMilliseconds < 350 && vpn == lastVpn)
                return;
            lastVpn = vpn;
            sinceClick.Restart();
            // Resolve the slot before Start dismisses and the game takes focus.
            BeginInvoke(
                (Action)
                    delegate
                    {
                        if (IsDisposed || app.paused)
                            return;
#if WINTOOL_TEST
                        if (vpn)
                            vpnPresses++;
                        else
                            zapPresses++;
#else
                        if (settings)
                            app.Go(vpn ? 2 : 3);
                        else
                            app.Connect(vpn);
#endif
                    }
            );
        }

        bool lastVpn;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Height;
            var ink = BackColor.GetBrightness() > .65 ? C(0x182337) : Color.White;
            Outline(g, this, d, C(0x46505f));
            using (var pen = new Pen(Color.FromArgb(65, ink)))
                for (int j = 1; j < Count; j++)
                    g.DrawLine(pen, j * Width / Count, d / 4, j * Width / Count, 3 * d / 4);
            for (int i = 0; i < Count; i++)
            {
                bool vpn = app.showVPN && i == 0,
                    live = vpn ? app.vpnRunning : app.zapRunning;
                int w = Width / Count,
                    x = i * w;
                if (i == hover)
                    Fill(g, new Rectangle(x + 3, 4, w - 6, d - 8), d / 2, Color.FromArgb(36, ink));
                var accent = ink == Color.White ? C(0x73ffcf) : C(0x00634b);
                if (i == Count - 1)
                {
                    DrawHammer(g, x + w / 2, d / 2, Math.Min(d - 5, d * app.iconScale / 155), ink);
                    continue;
                }
                if (vpn)
                {
                    using (
                        var f = new Font(
                            "Segoe UI",
                            Math.Max(9, Math.Min(w * .35f, d * .36f * app.iconScale / 100f)),
                            FontStyle.Bold,
                            GraphicsUnit.Pixel
                        )
                    )
                        TextRenderer.DrawText(
                            g,
                            "VPN",
                            f,
                            new Rectangle(x, 0, w, d - 3),
                            ink,
                            TextFormatFlags.NoPadding
                                | TextFormatFlags.HorizontalCenter
                                | TextFormatFlags.VerticalCenter
                        );
                    Fill(g, new Rectangle(x + w / 2 - 9, d - 9, 18, 3), 2, live ? accent : C(0x8293a8));
                }
                else
                    DrawLock(
                        g,
                        x + w / 2 - 1,
                        d / 2,
                        Math.Min(d * 14 / 10, d * app.iconScale / 100),
                        latch,
                        live ? accent : ink
                    );
            }
        }
    }

    static IntPtr DesktopList()
    {
        var view = Child(Child(zero, "Progman"), "SHELLDLL_DefView");
        if (view == zero)
            for (
                var worker = Child(zero, "WorkerW");
                worker != zero;
                worker = FindWindowEx(zero, worker, "WorkerW", null)
            )
            {
                view = Child(worker, "SHELLDLL_DefView");
                if (view != zero)
                    break;
            }
        return view == zero ? zero : Child(view, "SysListView32");
    }

    static int MediaKind(string path)
    {
        switch (Path.GetFileName(path).ToLowerInvariant())
        {
            case "музыка":
            case "music":
            case "аудио":
                return 1;
            case "фото":
            case "изображения":
            case "картинки":
            case "photos":
            case "pictures":
                return 2;
            case "видео":
            case "video":
            case "videos":
                return 3;
            default:
                return 0;
        }
    }

    static void MediaArt(Graphics g, int x, int y, int size, Color ink, int kind)
    {
        if (kind == 0)
        {
            FolderArt(g, x, y, size, ink);
            return;
        }
        var st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(x - size * .5f, y - size * .5f);
        g.ScaleTransform(size / 42f, size / 42f);
        using (var b = new SolidBrush(ink))
        using (var p = new Pen(ink, 4) { LineJoin = LineJoin.Round })
        {
            if (kind == 1)
            {
                g.FillEllipse(b, 3, 28, 13, 10);
                g.FillEllipse(b, 25, 23, 13, 10);
                g.DrawLines(
                    p,
                    new[] { new Point(14, 33), new Point(14, 10), new Point(36, 5), new Point(36, 28) }
                );
                g.DrawLine(p, 14, 14, 36, 9);
            }
            else if (kind == 2)
            {
                using (var box = Round(new Rectangle(2, 6, 38, 30), 6))
                    g.DrawPath(p, box);
                g.FillEllipse(b, 26, 11, 7, 7);
                g.FillPolygon(
                    b,
                    new[]
                    {
                        new Point(4, 30),
                        new Point(15, 17),
                        new Point(25, 27),
                        new Point(30, 22),
                        new Point(39, 31),
                        new Point(39, 35),
                        new Point(4, 35),
                    }
                );
            }
            else
            {
                Fill(g, new Rectangle(0, 9, 28, 24), 4, ink);
                g.FillPolygon(
                    b,
                    new[] { new Point(31, 17), new Point(42, 10), new Point(42, 32), new Point(31, 25) }
                );
            }
        }
        g.Restore(st);
    }

    static void FolderArt(Graphics g, int x, int y, int size, Color ink)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(x - size * .5f, y - size * .355f);
        g.ScaleTransform(size / 42f, size / 42f);
        using (var path = new GraphicsPath())
        using (var paint = new SolidBrush(ink))
        {
            path.AddArc(0, 0, 3, 3, 180, 90);
            path.AddLine(16, 0, 22, 6);
            path.AddArc(39, 6, 3, 3, 270, 90);
            path.AddArc(39, 27, 3, 3, 0, 90);
            path.AddArc(0, 27, 3, 3, 90, 90);
            path.CloseFigure();
            g.FillPath(paint, path);
        }
        g.Restore(state);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(
        int change,
        uint flags,
        [MarshalAs(UnmanagedType.LPWStr)] string path,
        IntPtr other
    );

    static string IconRoot
    {
        get
        {
#if WINTOOL_TEST
            return Path.Combine(Directory.GetCurrentDirectory(), "TestIcons");
#else
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"WinTool\FolderIcons"
            );
#endif
        }
    }

    static string FolderIcon(int color, int scale, int kind = 0)
    {
        string path = Path.Combine(
            IconRoot,
            String.Format(
                (kind == 0 ? "folder-solid-" : "folder-media" + kind + "-") + "{0}-{1}.ico",
                color,
                scale
            )
        );
        if (File.Exists(path))
            return path;
        Directory.CreateDirectory(IconRoot);
        var images = new List<byte[]>();
        int[] sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };
        foreach (int n in sizes)
        {
            using (var bitmap = new Bitmap(n, n))
            using (var g = Graphics.FromImage(bitmap))
            using (var ms = new MemoryStream())
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int w = (int)Math.Round(n * (.38 + .0032 * scale));
                MediaArt(g, n / 2, n / 2, w, accents[color], kind);
                bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                images.Add(ms.ToArray());
            }
        }
        using (
            var file = new BinaryWriter(
                new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            )
        )
        {
            file.Write((short)0);
            file.Write((short)1);
            file.Write((short)sizes.Length);
            int pos = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int n = sizes[i] % 256;
                file.Write((byte)n);
                file.Write((byte)n);
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)32);
                file.Write(images[i].Length);
                file.Write(pos);
                pos += images[i].Length;
            }
            foreach (var bytes in images)
                file.Write(bytes);
        }
        return path;
    }

    static string FolderConfig(string icon, bool wasReadOnly)
    {
        return "[.ShellClassInfo]\r\nIconResource="
            + icon
            + ",0\r\n;WinTool.Folder.v1="
            + (wasReadOnly ? "1" : "0")
            + "\r\n";
    }

    // SHFOLDERCUSTOMSETTINGS, FCSM_ICONFILE. Use the shell setter so that
    // Explorer invalidates its cached icon path as well as the thumbnail.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 8)]
    struct FolderSettings
    {
        public int size,
            mask;
        public IntPtr view,
            web;
        public int webLength;
        public IntPtr version,
            tip;
        public int tipLength;
        public IntPtr cls;
        public int flags;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string icon;
        public int iconLength,
            index;
        public IntPtr logo;
        public int logoLength;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SHGetSetFolderCustomSettings(ref FolderSettings settings, string path, int mode);

    // Add a removable icon override without discarding localized names or other settings.
    static bool OverrideIni(string dir, string ini, string icon)
    {
        var attr = File.GetAttributes(ini);
        if ((attr & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
            return false;
        byte[] bytes = File.ReadAllBytes(ini);
        var enc = System.Text.Encoding.Default;
        if (bytes.Length >= 2 && bytes[0] == 255 && bytes[1] == 254)
            enc = System.Text.Encoding.Unicode;
        else if (bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191)
            enc = System.Text.Encoding.UTF8;
        string original = enc.GetString(bytes);
        if (!String.Equals(Convert.ToBase64String(enc.GetBytes(original)), Convert.ToBase64String(bytes)))
            return false;
        const string header = "[.ShellClassInfo]",
            marker = ";AIW-Icon=",
            prefix = ";AIW-Saved:";
        int at = original.IndexOf(header, StringComparison.OrdinalIgnoreCase);
        int skip = original.StartsWith("\uFEFF", StringComparison.Ordinal) ? 1 : 0;
        const string extra = ";AIW-Section\r\n";
        string text = original;
        if (
            at < 0
            && icon != null
            && original.Substring(skip).TrimStart().StartsWith("[", StringComparison.Ordinal)
        )
        {
            text = original.Insert(skip, extra + header + "\r\n");
            at = skip + extra.Length;
        }
        if (at < 0 || (at > 0 && text[at - 1] != '\n' && text[at - 1] != '\uFEFF'))
            return false;
        at += header.Length;
        string pre = text.Substring(0, at),
            body = text.Substring(at);
        bool readOnly = (File.GetAttributes(dir) & FileAttributes.ReadOnly) != 0;
        var match = System.Text.RegularExpressions.Regex.Match(
            body,
            @"^\r\n;AIW-Icon=([01])\r\nIconResource=([^\r\n]+),0(?=\r?\n|$)"
        );
        if (match.Success)
        {
            if (!match.Groups[2].Value.StartsWith(IconRoot + @"\folder-", StringComparison.OrdinalIgnoreCase))
                return false;
            readOnly = match.Groups[1].Value == "1";
            body = body.Substring(match.Length).Replace("\n" + prefix, "\n");
        }
        else if (icon == null || body.Contains(marker) || body.Contains(prefix))
            return false;
        if (icon != null)
        {
            body = System.Text.RegularExpressions.Regex.Replace(
                body,
                @"(?im)^(?=[ \t]*Icon(Resource|File|Index)[ \t]*=)",
                prefix
            );
            body = "\r\n" + marker + (readOnly ? "1" : "0") + "\r\nIconResource=" + icon + ",0" + body;
        }
        string output = pre + body;
        if (
            icon == null
            && output.Substring(skip).StartsWith(extra + header + "\r\n", StringComparison.Ordinal)
        )
            output = output.Remove(skip, extra.Length + header.Length + 2);
        if (output == original || enc.GetString(enc.GetBytes(output)) != output)
            return false;
        using (var stream = new FileStream(ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            if (stream.Length != bytes.Length)
                return false;
            for (int i = 0; i < bytes.Length; i++)
                if (stream.ReadByte() != bytes[i])
                    return false;
            byte[] updated = enc.GetBytes(output);
            stream.Position = 0;
            stream.Write(updated, 0, updated.Length);
            stream.SetLength(updated.Length);
        }
        var flags = File.GetAttributes(dir);
        File.SetAttributes(
            dir,
            icon != null || readOnly ? flags | FileAttributes.ReadOnly : flags & ~FileAttributes.ReadOnly
        );
        SHChangeNotify(0x2000, 0x2005, dir, zero);
        return true;
    }

    static bool ConfigureFolder(string dir, string icon)
    {
        if (!PlainDirectory(dir))
            return false;
        string ini = Path.Combine(dir, "desktop.ini");
        var attributes = File.GetAttributes(dir);
        bool readOnly = (attributes & FileAttributes.ReadOnly) != 0;
        if (File.Exists(ini))
        {
            var info = new FileInfo(ini);
            if (info.Length > 65536 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return false;
            string data = File.ReadAllText(ini);
            string start = "[.ShellClassInfo]\r\nIconResource=" + IconRoot + @"\folder-";
            if (!data.StartsWith(start, StringComparison.Ordinal))
                return OverrideIni(dir, ini, icon);
            int end = data.IndexOf(",0\r\n", start.Length, StringComparison.Ordinal);
            if (end < 0)
                return false;
            string old = data.Substring(data.IndexOf("IconResource=", StringComparison.Ordinal) + 13);
            old = old.Substring(0, old.IndexOf(",0\r\n", StringComparison.Ordinal));
            readOnly = data == FolderConfig(old, true);
            if (!readOnly && data != FolderConfig(old, false))
                return false;
            if (old == icon)
                return false;
            if (icon == null)
                File.Delete(ini);
        }
        else if (icon == null)
            return false;
        else
        {
            using (var file = new FileStream(ini, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file, System.Text.Encoding.Unicode))
                writer.Write(FolderConfig(icon, readOnly));
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            File.SetAttributes(dir, attributes | FileAttributes.ReadOnly);
        }
        if (icon != null)
        {
            var settings = new FolderSettings
            {
                size = Marshal.SizeOf(typeof(FolderSettings)),
                mask = 16,
                icon = icon,
            };
            if (SHGetSetFolderCustomSettings(ref settings, dir, 2) < 0)
                throw new IOException("Windows не применила значок папки");
        }
        else if (!readOnly)
            File.SetAttributes(dir, attributes & ~FileAttributes.ReadOnly);
        SHChangeNotify(0x2000, 0x2005, dir, zero);
        return true;
    }

    static string UserDesktop
    {
        get
        {
#if WINTOOL_TEST
            return Path.Combine(Directory.GetCurrentDirectory(), "TestDesk");
#else
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
#endif
        }
    }

    static IEnumerable<string> DesktopEntries(bool links)
    {
        var roots = new List<string> { UserDesktop };
#if !WINTOOL_TEST
        string shared = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if (!String.Equals(shared, UserDesktop, StringComparison.OrdinalIgnoreCase))
            roots.Add(shared);
#endif
        foreach (string root in roots)
        {
            if (String.IsNullOrEmpty(root))
                continue;
            string[] paths;
            try
            {
                paths = links ? Directory.GetFiles(root, "*.lnk") : Directory.GetDirectories(root);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            foreach (string path in paths)
                yield return path;
        }
    }

    static void ClearBadges()
    {
        StyleLinks(true, 0, 0, null);
        try
        {
            foreach (string path in DesktopEntries(false))
            {
                try
                {
                    ConfigureFolder(path, null);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [
        ComImport,
        Guid("F676C15D-596A-4CE2-8234-33996F445DB1"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IThumbnailCache
    {
        [PreserveSig]
        int GetThumbnail(IntPtr item, uint size, uint flags, out IntPtr bitmap, out uint result, IntPtr id);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id, out IntPtr item);

    static void RefreshThumbnail(string dir)
    {
        // Discard cached folder previews. WTS_E_FAILEDEXTRACTION is expected
        // when a custom icon replaces a thumbnail. Explorer then uses the ICO.
        Guid iid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
        IntPtr item;
        if (SHCreateItemFromParsingName(dir, zero, ref iid, out item) != 0 || item == zero)
            return;
        IThumbnailCache cache = null;
        try
        {
            cache = (IThumbnailCache)
                Activator.CreateInstance(
                    Type.GetTypeFromCLSID(new Guid("50EF4544-AC9F-4A8E-B21B-8A26180DB13F"))
                );
            foreach (uint size in new uint[] { 256, 96, 48 })
            {
                IntPtr bitmap;
                uint result;
                if (cache.GetThumbnail(item, size, 4, out bitmap, out result, zero) >= 0 && bitmap != zero)
                    Marshal.Release(bitmap);
            }
        }
        catch (COMException) { }
        finally
        {
            Marshal.Release(item);
            if (cache != null)
                Marshal.ReleaseComObject(cache);
        }
    }

    // All writes run on the UI thread. Only one thumbnail helper may run;
    // a newer request replaces any pending one and gets the last refresh.
    Process folderWorker;
    bool refreshPending;
    int refreshAt;
    bool clearPending;
    int clearAt;

    void ScheduleFolderRefresh()
    {
        refreshAt = unchecked(Environment.TickCount + 60);
        refreshPending = true;
    }

    void FolderWork(int now)
    {
        if (clearPending && unchecked(now - clearAt) >= 0)
        {
            clearPending = false;
            if (!folderMode)
                ClearBadges();
        }
#if !WINTOOL_TEST
        if (folderWorker != null)
        {
            if (!folderWorker.HasExited)
                return;
            folderWorker.Dispose();
            folderWorker = null;
        }
        if (!refreshPending || paused || !folderMode || unchecked(now - refreshAt) < 0)
            return;
        refreshPending = false;
        try
        {
            folderWorker = Process.Start(
                new ProcessStartInfo(Application.ExecutablePath, "--refresh-folder-icons")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            );
        }
        catch (System.ComponentModel.Win32Exception) { }
#endif
    }

    static void RefreshFolderIcons()
    {
        var worker = new System.Threading.Thread(
            new System.Threading.ThreadStart(
                delegate
                {
                    foreach (int delay in new[] { 0, 450 })
                    {
                        System.Threading.Thread.Sleep(delay);
                        try
                        {
                            foreach (var dir in DesktopEntries(false))
                            {
                                try
                                {
                                    string ini = Path.Combine(dir, "desktop.ini");
                                    if (!PlainDirectory(dir) || !File.Exists(ini))
                                        continue;
                                    var info = new FileInfo(ini);
                                    if (
                                        info.Length > 65536
                                        || (info.Attributes & FileAttributes.ReparsePoint) != 0
                                        || !File.ReadAllText(ini)
                                            .Contains("IconResource=" + IconRoot + @"\folder-")
                                    )
                                        continue;
                                    RefreshThumbnail(dir);
                                    // Deliver attributes before requesting a fresh icon. Let Explorer
                                    // finish each notification before refreshing the desktop view.
                                    SHChangeNotify(0x800, 0x1005, dir, zero);
                                    SHChangeNotify(0x2000, 0x1005, dir, zero);
                                }
                                catch (IOException) { }
                                catch (UnauthorizedAccessException) { }
                            }
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            )
        );
        worker.SetApartmentState(System.Threading.ApartmentState.MTA);
        worker.Start();
        worker.Join();
    }

    void SetFolderMode(bool enabled)
    {
        folderMode = enabled;
        using (var key = Registry.CurrentUser.CreateSubKey(prefs))
            key.SetValue("DesktopFolders", enabled ? 1 : 0);
        clearPending = !enabled;
        if (!enabled)
        {
            clearAt = unchecked(Environment.TickCount + 400);
            StopFolderInput();
        }
        else if (!paused)
            ApplyFolderStyle();
    }

    void ChooseFolderColor(int color)
    {
        folderColor = color;
        using (var key = Registry.CurrentUser.CreateSubKey(prefs))
            key.SetValue("GridAccent", color);
        if (folderMode && !paused)
            ApplyFolderStyle();
    }

    void ApplyFolderStyle()
    {
        StyleLinks(false, folderColor, folderScale, null);
        try
        {
            foreach (string path in DesktopEntries(false))
            {
                try
                {
                    if (
                        (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.ReparsePoint))
                        == 0
                    )
                        ConfigureFolder(path, FolderIcon(folderColor, folderScale, MediaKind(path)));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            ScheduleFolderRefresh();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void RefreshBadges()
    {
        if (!folderMode || paused || spots == null)
            return;
        bool changedIcon = false;
        foreach (var spot in spots)
        {
            if (
                !String.Equals(
                    Path.GetDirectoryName(spot.path),
                    UserDesktop,
                    StringComparison.OrdinalIgnoreCase
                )
                && !String.Equals(
                    Path.GetDirectoryName(spot.path),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    StringComparison.OrdinalIgnoreCase
                )
            )
                continue;
            try
            {
                changedIcon |= ConfigureFolder(
                    spot.path,
                    FolderIcon(folderColor, folderScale, MediaKind(spot.path))
                );
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (changedIcon)
            ScheduleFolderRefresh();
    }

    sealed class LinkSpot
    {
        public Rectangle bounds;
        public string path;
    }

    static List<LinkSpot> FolderLocations(IntPtr list, Dictionary<string, string> links = null)
    {
        var spots = new List<LinkSpot>();
        if (list == zero || !IsWindowVisible(list))
            return spots;
        var dirs = new Dictionary<string, string>(StringComparer.Ordinal);
        if (links != null)
            foreach (var entry in links)
                dirs[entry.Key] = entry.Value;
        foreach (
            var root in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            }
        )
        {
            try
            {
                foreach (string dir in System.IO.Directory.GetDirectories(root))
                    dirs[System.IO.Path.GetFileName(dir)] = dir;
            }
            catch (Exception) { }
        }
        Guid guid = typeof(IAccessible).GUID;
        IAccessible a;
        if (AccessibleObjectFromWindow(list, 0xfffffffc, ref guid, out a) != 0 || a == null)
            return spots;
        try
        {
            int count = a.accChildCount;
            if (count < 1 || count > 4000)
                return spots;
            object[] items = new object[count];
            int got;
            AccessibleChildren(a, 0, count, items, out got);
            for (int i = 0; i < got; i++)
            {
                var child = items[i] as IAccessible;
                try
                {
                    var obj = child ?? a;
                    object id = child == null ? items[i] : 0;
                    if (Convert.ToInt32(obj.get_accRole(id)) != 34)
                        continue;
                    string path,
                        name = obj.get_accName(id);
                    if (String.IsNullOrEmpty(name) || !dirs.TryGetValue(name, out path))
                        continue;
                    int x,
                        y,
                        w,
                        h;
                    obj.accLocation(out x, out y, out w, out h, id);
                    if (w > 0 && h > 0 && w < 600 && h < 600)
                        spots.Add(new LinkSpot { bounds = new Rectangle(x, y, w, h), path = path });
                }
                catch (Exception) { }
                finally
                {
                    if (child != null && Marshal.IsComObject(child))
                        Marshal.ReleaseComObject(child);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(a);
        }
        // Two shortcuts can point at the same target. Reject only ambiguous hit boxes.
        var seen = new HashSet<Rectangle>();
        var duplicates = new HashSet<Rectangle>();
        foreach (var spot in spots)
            if (!seen.Add(spot.bounds))
                duplicates.Add(spot.bounds);
        spots.RemoveAll(
            delegate(LinkSpot spot)
            {
                return duplicates.Contains(spot.bounds);
            }
        );
        return spots;
    }

    delegate IntPtr MouseProc(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    static extern IntPtr SetWindowsHookEx(int type, MouseProc cb, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr handle);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetModuleHandle(string name);

    IntPtr desktop,
        mouseHook;
    MouseProc mouseProc;
    List<LinkSpot> spots = new List<LinkSpot>();
    readonly Stopwatch scan = new Stopwatch();
    uint firstTime;
    int folderGeneration;

    // Keep a stable UI handle even if the last popup was closed or the taskbar is hidden.
    Control folderDispatch;
    Control FolderDispatch
    {
        get
        {
            if (folderDispatch == null)
            {
                folderDispatch = new Control();
                folderDispatch.CreateControl();
            }
            return folderDispatch;
        }
    }
    long linkSignature;
    Dictionary<string, string> cachedLinks;
    bool readingDesktop;
    Point firstPoint;
    string firstPath,
        pendingPath;
    FolderPopup folder;

    LinkSpot HitFolder(Point p)
    {
        if (desktop != zero && WindowFromPoint(p) == desktop)
            foreach (var spot in spots)
                if (spot.bounds.Contains(p))
                    return spot;
        return null;
    }

    void RefreshFolders()
    {
        if (readingDesktop || desktop == zero)
            return;
        readingDesktop = true;
        var list = desktop;
        var dispatch = FolderDispatch;
        int generation = folderGeneration;
        System.Threading.ThreadPool.QueueUserWorkItem(
            delegate
            {
                List<LinkSpot> found = null;
                bool linksChanged = false;
                try
                {
                    long signature = 0;
                    foreach (string dir in DesktopEntries(false))
                        signature ^= dir.GetHashCode();
                    foreach (string file in DesktopEntries(true))
                        signature ^= File.GetLastWriteTimeUtc(file).Ticks ^ file.GetHashCode();
                    if (signature != linkSignature || cachedLinks == null)
                    {
                        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        StyleLinks(false, 0, 0, links);
                        cachedLinks = links;
                        linkSignature = signature;
                        linksChanged = true;
                    }
                    found = FolderLocations(list, cachedLinks);
                }
                catch (Exception) { }
                try
                {
                    dispatch.BeginInvoke(
                        (Action)
                            delegate
                            {
                                readingDesktop = false;
                                if (
                                    list != desktop
                                    || generation != folderGeneration
                                    || paused
                                    || !folderMode
                                )
                                    return;
                                if (found == null)
                                    return;
                                spots = found;
                                scan.Restart();
                                RefreshBadges();
                                if (linksChanged)
                                    ApplyFolderStyle();
                            }
                    );
                }
                catch (InvalidOperationException) { }
            }
        );
    }

    bool chipDown;
    int quickRelease;

    bool QuickUnderShell(Point p)
    {
        if (!shellOpen || fullScreen || !quick.Visible || !quick.Bounds.Contains(p))
            return false;
        Point local = quick.PointToClient(p);
        if (quick.Region != null && !quick.Region.IsVisible(local))
            return false;
        var hit = WindowFromPoint(p);
        var root = GetAncestor(hit, 2);
        return hit == quick.Handle || root == current || root == focus;
    }

    bool NeedsChip(Point p)
    {
        if (!chip.Visible || !groupTray || !chip.Bounds.Contains(p))
            return false;
        var hit = WindowFromPoint(p);
        return hit != chip.Handle
            && (GetAncestor(hit, 2) == current || (shellOpen && GetAncestor(hit, 2) == focus));
    }

    void WatchDesktop()
    {
        Point cursor = Control.MousePosition;
        bool shell =
            quickRelease != 0
            || chipDown
            || (shellOpen && quick.Visible)
            || (chip.Visible && groupTray && (shellOpen || NeedsChip(cursor)));
        if (folderMode && (desktop == zero || !IsWindow(desktop)))
        {
            desktop = DesktopList();
            scan.Reset();
            spots.Clear();
            firstPath = pendingPath = null;
        }
        // Keep listening across popup deactivation, including the first click back on the desktop.
        bool watch =
            folderMode
            && desktop != zero
            && (!fullScreen || folder != null || WindowFromPoint(cursor) == desktop);
        if (shell || watch || pendingPath != null)
        {
            if (mouseHook == zero)
                mouseHook = SetWindowsHookEx(14, mouseProc, GetModuleHandle(null), 0);
        }
        else if (mouseHook != zero)
            DropHook();
        if (pendingPath != null && unchecked((uint)Environment.TickCount - firstTime) > 2000)
            pendingPath = firstPath = null;
        if (!watch || readingDesktop)
            return;
        if (
            !scan.IsRunning
            || (
                scan.ElapsedMilliseconds > 500 && WindowFromPoint(cursor) == desktop
                || scan.ElapsedMilliseconds > 4000
            )
        )
            RefreshFolders();
    }

    void DropHook()
    {
        chipDown = false;
        quickRelease = 0;
        if (mouseHook != zero)
        {
            UnhookWindowsHookEx(mouseHook);
            mouseHook = zero;
        }
        firstPath = pendingPath = null;
    }

    void DisableFolders()
    {
        clearPending = false;
        StopFolderInput();
        ClearBadges();
        if (folderWorker != null)
        {
            folderWorker.Dispose();
            folderWorker = null;
        }
    }

    void StopFolderInput()
    {
        refreshPending = false;
        DropHook();
        folderGeneration++;
        scan.Reset();
        spots.Clear();
        if (folder != null && !folder.IsDisposed)
            folder.Close();
    }

    IntPtr FolderClick(int code, IntPtr msg, IntPtr data)
    {
        if (code == 0 && !paused)
        {
            int button = msg.ToInt32();
            if (quickRelease != 0 && button == quickRelease)
            {
                quickRelease = 0;
                return new IntPtr(1);
            }
            if (shellOpen && (button == 0x201 || button == 0x204))
            {
                var at = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
                if (QuickUnderShell(at))
                {
                    quickRelease = button + 1;
                    quick.Press(at.X - quick.Left, button == 0x204);
                    return new IntPtr(1);
                }
            }
        }
        if (code == 0 && !paused && (msg.ToInt32() == 0x201 || msg.ToInt32() == 0x202))
        {
            if (msg.ToInt32() == 0x202 && chipDown)
            {
                chipDown = false;
                return new IntPtr(1);
            }
            if (
                msg.ToInt32() == 0x201
                && NeedsChip(new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4)))
            )
            {
                chipDown = true;
                chip.BeginInvoke(new Action(ToggleTray));
                return new IntPtr(1);
            }
        }
        if (code == 0 && !paused && folderMode && (msg.ToInt32() == 0x201 || msg.ToInt32() == 0x202))
        {
            try
            {
                Point p = new Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4));
                uint time = unchecked((uint)Marshal.ReadInt32(data, 16));
                if (FolderButton(msg.ToInt32() == 0x201, p, HitFolder(p), time, Control.ModifierKeys))
                    return new IntPtr(1);
            }
            catch (Exception)
            {
                firstPath = pendingPath = null;
            }
        }
        return CallNextHookEx(mouseHook, code, msg, data);
    }

    bool FolderButton(bool down, Point p, LinkSpot hit, uint time, Keys modifiers)
    {
        if (!down)
        {
            if (pendingPath == null)
            {
                if (hit == null || hit.path != firstPath)
                    firstPath = null;
                return false;
            }
            string path = pendingPath;
            pendingPath = firstPath = null;
            if (hit != null && hit.path == path)
            {
                int request = ++openRequest;
                int generation = folderGeneration;
                // Post after button-up, without waiting for the taskbar polling timer.
                FolderDispatch.BeginInvoke(
                    (Action)
                        delegate
                        {
                            if (request == openRequest && generation == folderGeneration)
                                ShowFolder(path, p);
                        }
                );
            }
            return true;
        }
        pendingPath = null;
        if (hit == null || modifiers != Keys.None)
        {
            firstPath = null;
            return false;
        }
        Size size = SystemInformation.DoubleClickSize;
        if (
            firstPath == hit.path
            && unchecked(time - firstTime) <= SystemInformation.DoubleClickTime
            && Math.Abs(firstPoint.X - p.X) <= size.Width / 2
            && Math.Abs(firstPoint.Y - p.Y) <= size.Height / 2
        )
        {
            pendingPath = hit.path;
            return true;
        }
        firstPath = hit.path;
        firstPoint = p;
        firstTime = time;
        return false;
    }

    int openRequest;

    void ShowFolder(string path, Point p)
    {
        if (!folderMode || paused || !Directory.Exists(path))
            return;
        if (folder != null && !folder.IsDisposed)
            folder.Close();
        var popup = new FolderPopup(path, p, cols, folderColor, folderTheme, folderScale);
        folder = popup;
        popup.FormClosed += delegate
        {
            if (folder == popup)
                folder = null;
        };
        popup.Show();
        if (!popup.IsDisposed)
        {
            popup.Activate();
            if (!popup.IsDisposed)
                SetForegroundWindow(popup.Handle);
        }
    }

    sealed class FolderPopup : Form
    {
        string dir,
            title;
        readonly int cols,
            color;
        Point position;
        readonly List<string> files = new List<string>();
        readonly Dictionary<string, Icon> icons = new Dictionary<string, Icon>();
        int page,
            hover = -1;
        string error;
        const int header = 54;
        readonly int cell,
            iconSize;
        FolderState grid;
        int perPage
        {
            get { return grid.PerPage; }
        }
        int pageCount
        {
            get { return grid.Pages; }
        }

        void SyncGrid()
        {
            grid = new FolderState(files.Count, cols, page, error != null);
            page = grid.Page;
        }

        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

        public FolderPopup(string path, Point at, int columns, int accent, int theme = 0, int scale = 100)
        {
            iconSize = 32 * scale / 100;
            cell = 88 + iconSize - 32;
            cols = columns;
            color = accent;
            dir = path;
            title = Path.GetFileName(dir);
            Text = "All in Windows • Папка";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = surfaces[theme];
            Cursor = Cursors.Hand;
            Reload();
            position = at;
            Shape(Full);
            SetStyle(ControlStyles.ResizeRedraw, true);
            // Keep the native client size and the painted grid identical throughout opening.
            if (Object.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + prefs, "ReduceMotion", 0), 0))
            {
                Opacity = .65;
                anim.Tick += delegate
                {
                    double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / 150);
                    Opacity = 1 - .35 * (1 - t) * (1 - t);
                    if (t >= 1)
                        anim.Stop();
                };
                Shown += delegate
                {
                    if (!IsDisposed)
                    {
                        clock.Restart();
                        anim.Start();
                    }
                };
            }
            Load += delegate
            {
                LoadIcons();
            };
            bool closing = false;
            FormClosing += delegate
            {
                closing = true;
            };
            Deactivate += delegate
            {
                if (!closing && !IsDisposed && Visible && IsHandleCreated)
                    BeginInvoke(
                        (Action)
                            delegate
                            {
                                if (!closing && !IsDisposed && Visible && !ContainsFocus)
                                    Close();
                            }
                    );
            };
            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                    Close();
                if (e.KeyCode == Keys.Enter)
                {
                    Close();
                    Island.Launch(dir, "", false);
                    return;
                }
                if (e.KeyCode == Keys.F5)
                {
                    hover = -1;
                    Reload();
                    Shape(Full);
                    LoadIcons();
                    Invalidate();
                    return;
                }
                if (e.KeyCode == Keys.PageDown)
                    Turn(1);
                if (e.KeyCode == Keys.PageUp)
                    Turn(-1);
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                anim.Dispose();
                ClearIcons();
            }
            base.Dispose(disposing);
        }

        volatile int iconGeneration;
        readonly Dictionary<string, Icon> readyIcons = new Dictionary<string, Icon>();

        void ClearIcons()
        {
            lock (readyIcons)
            {
                iconGeneration++;
                foreach (var icon in readyIcons.Values)
                    icon.Dispose();
                readyIcons.Clear();
            }
            foreach (var icon in icons.Values)
                icon.Dispose();
            icons.Clear();
        }

        void ApplyIcons()
        {
            lock (readyIcons)
            {
                if (readyIcons.Count == 0)
                    return;
                foreach (var pair in readyIcons)
                    icons[pair.Key] = pair.Value;
                readyIcons.Clear();
            }
            Invalidate();
        }

#if WINTOOL_TEST
        public bool IconsReady
        {
            get { return icons.Count == Math.Min(perPage, files.Count - page * perPage); }
        }

        public void TestTurn(int delta)
        {
            Turn(delta);
        }
#endif

        void Reload()
        {
            ClearIcons();
            error = null;
            files.Clear();
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(dir))
                {
                    try
                    {
                        if ((File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                            files.Add(path);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                files.Sort(StringComparer.CurrentCultureIgnoreCase);
            }
            catch (Exception)
            {
                error = "Нет доступа к папке";
            }
            if (error != null)
                files.Clear();
            SyncGrid();
        }

        int Full
        {
            get { return header + Math.Max(1, Math.Min(3, (files.Count + cols - 1) / cols)) * cell + 40; }
        }

        void Shape(int h)
        {
            var ar = Screen.FromPoint(position).WorkingArea;
            int w = cols * cell + 22;
            Bounds = new Rectangle(
                Math.Max(ar.Left, Math.Min(position.X - w / 2, ar.Right - w)),
                Math.Max(ar.Top, Math.Min(position.Y - 24, ar.Bottom - h)),
                w,
                h
            );
            ShapeIsland(this, 44);
            Invalidate();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ShellInfo
        {
            public IntPtr icon;
            public int index;
            public uint attributes;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string display;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string type;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, out ShellInfo info, uint size, uint flags);

        void LoadIcons()
        {
            int start = page * perPage;
            if (start >= files.Count)
                return;
            var paths = files.GetRange(start, Math.Min(perPage, files.Count - start));
            int request = iconGeneration;
            // Shell extensions for shortcuts and custom icons can require an STA.
            var worker = new System.Threading.Thread(
                new System.Threading.ThreadStart(
                    delegate
                    {
                        foreach (var path in paths)
                        {
                            if (request != iconGeneration)
                                return;
                            Icon icon = null;
                            try
                            {
                                ShellInfo si;
                                SHGetFileInfo(
                                    path,
                                    0,
                                    out si,
                                    (uint)Marshal.SizeOf(typeof(ShellInfo)),
                                    0x100
                                );
                                if (si.icon != zero)
                                {
                                    try
                                    {
                                        icon = (Icon)Icon.FromHandle(si.icon).Clone();
                                    }
                                    finally
                                    {
                                        DestroyIcon(si.icon);
                                    }
                                }
                            }
                            catch (Exception) { }
                            if (icon == null)
                                try
                                {
                                    icon = Icon.ExtractAssociatedIcon(path);
                                }
                                catch (Exception) { }
                            if (icon == null)
                                continue;
                            lock (readyIcons)
                            {
                                if (request != iconGeneration)
                                {
                                    icon.Dispose();
                                    return;
                                }
                                readyIcons[path] = icon;
                            }
                            try
                            {
                                BeginInvoke((Action)ApplyIcons);
                            }
                            catch (InvalidOperationException)
                            {
                                return;
                            }
                        }
                    }
                )
            );
            worker.IsBackground = true;
            worker.SetApartmentState(System.Threading.ApartmentState.STA);
            worker.Start();
        }

        int IndexAt(Point p)
        {
            if (p.X < 11 || p.X >= Width - 11 || p.Y < header || p.Y >= Height - 40)
                return -1;
            int i = page * perPage + (p.X - 11) / cell + cols * ((p.Y - header) / cell);
            return i < files.Count ? i : -1;
        }

        void Turn(int n)
        {
            int next = Math.Min(pageCount - 1, Math.Max(0, page + n));
            if (page == next)
                return;
            page = next;
            SyncGrid();
            ClearIcons();
            hover = -1;
            LoadIcons();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Turn(e.Delta > 0 ? -1 : 1);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int next = IndexAt(e.Location);
            if (hover != next)
            {
                hover = next;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
                return;
            if (e.Y < header)
            {
                if (e.X > Width - 52)
                    Close();
                return;
            }
            int i = IndexAt(e.Location);
            string path = null;
            if (i >= 0)
                path = files[i];
            else if (e.Y >= Height - 40)
            {
                if (e.X > Width - 46)
                    Turn(1);
                else if (e.X > Width - 92)
                    Turn(-1);
                else if (e.X < Width - 136)
                    path = dir;
            }
            if (path != null)
            {
                Close();
                Island.Launch(path, "", false);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintGrid(e.Graphics);
        }

        void PaintGrid(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var accent = accents[color];
            using (
                var grad = new LinearGradientBrush(
                    ClientRectangle,
                    Color.FromArgb(35, accent),
                    Color.FromArgb(2, accent),
                    15f
                )
            )
                g.FillRectangle(grad, ClientRectangle);
            Outline(g, this, 44, Color.FromArgb(68, accent));
            FolderMark(g, 20, 19, 22, accent);
            Txt(g, title, new Rectangle(53, 0, Width - 108, header), 16, Color.White, true);
            Txt(
                g,
                "\uE8BB",
                new Rectangle(Width - 48, 0, 38, header),
                15,
                accent,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            if (Height <= header)
                return;
            for (int i = page * perPage; i < Math.Min(files.Count, (page + 1) * perPage); i++)
            {
                int x = 11 + i % cols * cell,
                    y = header + (i % perPage) / cols * cell;
                if (i == hover)
                    Fill(g, new Rectangle(x + 1, y + 1, cell - 2, cell - 2), 12, Color.FromArgb(32, accent));
                Icon icon;
                if (!icons.TryGetValue(files[i], out icon))
                    icon = SystemIcons.Application;
                g.DrawIcon(icon, new Rectangle(x + (cell - iconSize) / 2, y + 9, iconSize, iconSize));
                string name = Path.GetFileName(files[i]);
                if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    name = Path.GetFileNameWithoutExtension(name);
                Txt(
                    g,
                    name,
                    new Rectangle(x + 3, y + 11 + iconSize, cell - 6, 32),
                    12,
                    Color.White,
                    false,
                    1
                );
            }
            if (files.Count == 0)
            {
                Txt(
                    g,
                    error ?? "Папка пуста",
                    new Rectangle(4, header + cell / 2 - 26, Width - 8, 25),
                    15,
                    Color.White,
                    true,
                    1
                );
                Txt(
                    g,
                    PanelText.Folder(grid),
                    new Rectangle(4, header + cell / 2, Width - 8, 24),
                    12,
                    Color.White,
                    false,
                    1
                );
            }
            int y0 = Full - 40;
            Txt(g, "Открыть в Проводнике", new Rectangle(18, y0, Width - 140, 34), 12, accent);
            Txt(
                g,
                (page + 1) + " / " + pageCount,
                new Rectangle(Width - 136, y0, 50, 34),
                12,
                Color.White,
                false,
                1
            );
            Txt(g, "‹       ›", new Rectangle(Width - 88, y0, 80, 30), 22, Color.White, false, 1);
        }
    }
}
