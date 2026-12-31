using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Accessibility;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("All in Windows")]
[assembly: System.Reflection.AssemblyCompany("Lorin")]
[assembly: System.Reflection.AssemblyProduct("All in Windows")]
[assembly: System.Reflection.AssemblyCopyright("© Lorin & tapokhd")]
[assembly: System.Reflection.AssemblyVersion("1.12.6.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.12.6.0")]

partial class Island : Form
{
    static IntPtr zero = IntPtr.Zero;

    [DllImport("user32.dll")]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);

    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(
        IntPtr h,
        uint obj,
        ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IAccessible acc
    );

    [DllImport("oleacc.dll")]
    static extern int AccessibleChildren(
        IAccessible a,
        int start,
        int count,
        [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] kids,
        out int n
    );

    struct RECT
    {
        public int l,
            t,
            r,
            b;
    }

    static Rectangle Rect(IntPtr h)
    {
        RECT r;
        return GetWindowRect(h, out r) ? Rectangle.FromLTRB(r.l, r.t, r.r, r.b) : Rectangle.Empty;
    }

    static IntPtr Child(IntPtr h, string c)
    {
        return FindWindowEx(h, zero, c, null);
    }

    static int Span(IntPtr list, Rectangle box)
    {
        Guid g = typeof(IAccessible).GUID;
        IAccessible a;
        if (AccessibleObjectFromWindow(list, 0xfffffffc, ref g, out a) != 0 || a == null)
            return 0;
        int right = 0;
        try
        {
            int n = a.accChildCount;
            if (n <= 0 || n > 1024)
                return 0;
            object[] items = new object[n];
            int got;
            AccessibleChildren(a, 0, n, items, out got);
            for (int i = 0; i < got; i++)
            {
                var child = items[i] as IAccessible;
                try
                {
                    int x,
                        y,
                        w,
                        h;
                    (child ?? a).accLocation(out x, out y, out w, out h, child == null ? items[i] : 0);
                    if (
                        w > 0
                        && Convert.ToInt32((child ?? a).get_accRole(child == null ? items[i] : 0)) != 59
                        && h > 0
                        && x >= box.Left
                        && y >= box.Top
                        && y < box.Bottom
                    )
                        right = Math.Max(right, x + w - box.Left);
                }
                catch (COMException) { }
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
        return right;
    }

    struct Placement
    {
        public IntPtr parent;
        public int x,
            y;
    }

    readonly Dictionary<IntPtr, Placement> offsets = new Dictionary<IntPtr, Placement>();

    // A previous session may have left Start centred. Its native origin
    // is relative to Shell_TrayWnd, including on monitors left of primary.
    static int NativeButtonX(string cls, int x)
    {
        return cls == "Start" ? 0 : x;
    }

    void RememberButton(IntPtr h)
    {
        if (h == zero || offsets.ContainsKey(h))
            return;
        var parent = GetParent(h);
        RECT r,
            p;
        if (parent != zero && GetWindowRect(h, out r) && GetWindowRect(parent, out p))
            offsets[h] = new Placement
            {
                parent = parent,
                x = parent == current ? NativeButtonX(GetClass(h), r.l - p.l) : r.l - p.l,
                y = r.t - p.t,
            };
    }

    static void FlushShell(IntPtr bar)
    {
        IntPtr result;
        if (bar != zero && IsWindow(bar))
            SendMessageTimeout(bar, 0, zero, zero, 2, 350, out result);
    }

    static void RestorePosition(IntPtr h, IntPtr parent, int x, int y)
    {
        if (parent == zero || !IsWindow(h) || GetParent(h) != parent)
            return;
        SetWindowPos(h, zero, x, y, 0, 0, 0x4015);
    }

    void RestoreButtons()
    {
        foreach (var pair in offsets)
        {
            var original = pair.Value;
            RestorePosition(pair.Key, original.parent, original.x, original.y);
        }
        offsets.Clear();
    }

    readonly HashSet<IntPtr> hidden = new HashSet<IntPtr>();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly EventWaitHandle stop;
    bool centered = true;
    bool paused,
        background = true;
    IntPtr current;
    const string NameApp = "WinTool";
    protected override bool ShowWithoutActivation
    {
        get { return true; }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x080000a0;
            return p;
        }
    }

    static GraphicsPath Round(Rectangle r, int d)
    {
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // Native window region, background and stroke share one physical-pixel contour.
    static GraphicsPath FramePath(Rectangle bounds, int diameter)
    {
        bounds.Inflate(-1, -1);
        return Round(bounds, Math.Max(1, Math.Min(diameter - 2, Math.Min(bounds.Width, bounds.Height))));
    }

    static void ShapeIsland(Form window, int diameter)
    {
        using (var path = FramePath(window.ClientRectangle, diameter))
            window.Region = new Region(path);
    }

    static void Outline(Graphics g, Form window, int diameter, Color color)
    {
        var state = g.Save();
        g.ResetTransform();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var bounds = window.ClientRectangle;
        bounds.Inflate(-1, -1);
        using (var path = FramePath(bounds, Math.Max(4, diameter - 2)))
        using (var pen = new Pen(color, 1.25f))
        {
            pen.LineJoin = LineJoin.Round;
            g.DrawPath(pen, path);
        }
        g.Restore(state);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Outline(e.Graphics, this, Height, Color.FromArgb(70, 80, 95));
    }

    static Icon Logo()
    {
        return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    }

#if WINTOOL_TEST
    static readonly string prefs = @"Software\WinToolTest_" + Guid.NewGuid().ToString("N");
    static readonly string runKey = prefs + @"\Run";
#else
    const string prefs = @"Software\WinTool",
        runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
#endif
    readonly EventWaitHandle open;
    bool single = true;
    int pad = 13,
        alpha = 82,
        tint = 0;
    int iconScale = 100;
    static readonly string[] schemeNames =
    {
        "Графит",
        "Синий",
        "Бирюза",
        "Слива",
        "Сталь",
        "Бордо",
        "Ночь",
        "Монохром",
    };
    static readonly Color[] surfaces =
    {
        C(0x101724),
        C(0x122e57),
        C(0x062b2f),
        C(0x382746),
        C(0x38485e),
        C(0x38272e),
        C(0x10111a),
        C(0x202023),
    };
    static readonly string[] accentNames = { "Мята", "Синий", "Сирень", "Персик", "Роза", "Лайм" };
    const int minScale = 75,
        maxScale = 175;
    Color[] colors
    {
        get { return surfaces; }
    }

    int ReadTheme(string key, int[] legacy)
    {
        int stored = Read(key + "Palette", -1, -1, surfaces.Length - 1);
        return stored < 0 ? legacy[Read(key, 0, 0, legacy.Length - 1)] : stored;
    }

    Form panel;
    ToolStripMenuItem pause;

    int Read(string name, int def, int min, int max)
    {
        object v = Registry.GetValue(@"HKEY_CURRENT_USER\" + prefs, name, def);
        return v is int ? Math.Max(min, Math.Min(max, (int)v)) : def;
    }

    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(
        IntPtr h,
        uint msg,
        IntPtr w,
        IntPtr l,
        uint options,
        uint timeout,
        out IntPtr result
    );

    static void Normal(IntPtr h)
    {
        IntPtr result;
        SendMessageTimeout(h, 0x031E, IntPtr.Zero, IntPtr.Zero, 2, 500, out result);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Accent
    {
        public int state,
            flags,
            color,
            animation;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Data
    {
        public int attr;
        public IntPtr data;
        public int size;
    }

    [DllImport("user32.dll")]
    static extern bool SetWindowCompositionAttribute(IntPtr h, ref Data d);

    bool clearPanel = true;

    [DllImport("user32.dll")]
    static extern bool GetWindowCompositionAttribute(IntPtr h, ref Data d);

    IntPtr cleared;
    Accent? originalAccent;

    void ClearPanel(IntPtr bar)
    {
        if (!clearPanel || SystemInformation.HighContrast)
        {
            ResetPanel();
            return;
        }
        var a = new Accent
        {
            state = 2,
            flags = 2,
            color = 0,
        };
        var d = new Data { attr = 19, size = Marshal.SizeOf(typeof(Accent)) };
        d.data = Marshal.AllocHGlobal(d.size);
        try
        {
            if (cleared != bar)
            {
                originalAccent = null;
                try
                {
                    if (GetWindowCompositionAttribute(bar, ref d))
                        originalAccent = (Accent)Marshal.PtrToStructure(d.data, typeof(Accent));
                }
                catch (EntryPointNotFoundException) { }
            }
            Marshal.StructureToPtr(a, d.data, false);
            if (SetWindowCompositionAttribute(bar, ref d))
                cleared = bar;
        }
        catch (EntryPointNotFoundException)
        {
            clearPanel = false;
        }
        finally
        {
            Marshal.FreeHGlobal(d.data);
        }
    }

    void ResetPanel()
    {
        if (cleared != zero && cleared == Child(zero, "Shell_TrayWnd"))
        {
            bool restored = false;
            if (originalAccent.HasValue)
            {
                var d = new Data { attr = 19, size = Marshal.SizeOf(typeof(Accent)) };
                d.data = Marshal.AllocHGlobal(d.size);
                try
                {
                    Marshal.StructureToPtr(originalAccent.Value, d.data, false);
                    restored = SetWindowCompositionAttribute(cleared, ref d);
                }
                catch (EntryPointNotFoundException) { }
                finally
                {
                    Marshal.FreeHGlobal(d.data);
                }
            }
            if (!restored)
                Normal(cleared);
        }
        originalAccent = null;
        cleared = zero;
    }

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point pt);

    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr h, int flags);

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    static extern IntPtr GetParent(IntPtr h);

    // Keep input on the original shell controls. Only the chevron is interactive.
    sealed class TraySurface : Form
    {
        readonly bool button;
        readonly ToolTip tip;
        bool compact,
            hot;
        public int iconScale = 100;
        double rotation;

        public void Turn(double progress)
        {
            if (rotation != progress)
            {
                rotation = progress;
                Invalidate();
            }
        }

        readonly bool search;

        public TraySurface(bool interactive, bool magnifier = false)
        {
            search = magnifier;

            button = interactive;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(18, 23, 33);
            if (button)
            {
                Text = "All in Windows • Системные значки";
                AccessibleRole = AccessibleRole.PushButton;
                Cursor = Cursors.Hand;
                tip = new ToolTip { ShowAlways = true, InitialDelay = 450 };
                if (search)
                {
                    Text = "All in Windows • Поиск";
                    AccessibleName = "Поиск Windows";
                    tip.SetToolTip(this, "Поиск Windows (Win+S)");
                }
                MouseEnter += delegate
                {
                    hot = true;
                    Invalidate();
                };
                MouseLeave += delegate
                {
                    hot = false;
                    Invalidate();
                };
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tip != null)
                tip.Dispose();
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            // Handle the down edge without activating a separate application
            // or waiting for the game to release mouse capture on button up.
            if (button && m.Msg == 0x21)
            {
                m.Result = new IntPtr(3);
                return;
            }
            if (button && (m.Msg == 0x201 || m.Msg == 0x203))
            {
                if (Pressed != null)
                    Pressed();
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        public event Action Pressed;
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= button ? 0x08000080 : 0x080000a0;
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = ClientSize.Width,
                h = ClientSize.Height;
            if (w < 6 || h < 6)
                return;
            if (button)
            {
                if (hot)
                    using (var brush = new SolidBrush(Color.FromArgb(48, 255, 255, 255)))
                        g.FillEllipse(brush, 0, 0, w - 1, h - 1);
                float cx = (w - 1) * .5f,
                    cy = (h - 1) * .5f,
                    k = h / 6f * iconScale / 100f,
                    dx = k * .5f;
                if (search)
                {
                    float radius = Math.Min(h * .32f, k * 1.35f);
                    using (var glass = new Pen(Color.White, Math.Max(1.5f, h / 18f)))
                    {
                        glass.StartCap = glass.EndCap = LineCap.Round;
                        g.DrawEllipse(glass, cx - radius * .65f, cy - radius * 1.35f, 2 * radius, 2 * radius);
                        g.DrawLine(
                            glass,
                            cx - .36f * radius,
                            cy + .36f * radius,
                            cx - 1.36f * radius,
                            cy + 1.36f * radius
                        );
                    }
                    return;
                }
                g.TranslateTransform(cx, cy);
                g.RotateTransform((float)(rotation * 180));
                g.TranslateTransform(-cx, -cy);
                using (var pen = new Pen(Color.White, Math.Max(1.7f, h / 15f)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(
                        pen,
                        new PointF[]
                        {
                            new PointF(cx - dx, cy - k),
                            new PointF(cx + dx, cy),
                            new PointF(cx - dx, cy + k),
                        }
                    );
                }
            }
            else
            {
                Outline(g, this, h, Color.FromArgb(70, 80, 95));
            }
        }

        public void Place(Rectangle target, IntPtr bar, Color color, int opacity, bool folded)
        {
            bool moved = Bounds != target || !Visible;
            if (button && !search && (compact != folded || AccessibleName == null))
            {
                compact = folded;
                AccessibleName = folded ? "Развернуть системные значки" : "Свернуть системные значки";
                tip.SetToolTip(this, AccessibleName + "  (Win+B)");
                Invalidate();
            }
            if (BackColor != color)
                BackColor = color;
            if (Math.Abs(Opacity - opacity / 100.0) > 0.001)
                Opacity = opacity / 100.0;
            if (moved)
            {
                Bounds = target;
                ShapeIsland(this, Height);
                if (!Visible)
                    Show();
                Invalidate();
            }
        }
    }

    // On Windows 10 the selected button is painted over the transparent bar.
    // Replace only flat highlight pixels with the island surface. Native icons,
    // progress lines and input stay on the shell window underneath.
    sealed class TileMask : Form
    {
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);

        [DllImport("user32.dll")]
        static extern bool IsHungAppWindow(IntPtr h);

        static readonly Color key = Color.Magenta;
        Bitmap capture,
            layer;
        int[] pixels,
            paint;
        int lastHash;
        bool busy;
        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x080800a0;
                return p;
            }
        }

        public TileMask()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = TransparencyKey = key;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (layer != null)
                e.Graphics.DrawImageUnscaled(layer, 0, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (capture != null)
                    capture.Dispose();
                if (layer != null)
                    layer.Dispose();
            }
            base.Dispose(disposing);
        }

        static Bitmap Buffer(Bitmap old, int width, int height)
        {
            if (old != null)
                old.Dispose();
            return new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        }

        static void Transfer(Bitmap b, int[] data, bool write)
        {
            var bits = b.LockBits(
                new Rectangle(0, 0, b.Width, b.Height),
                write
                    ? System.Drawing.Imaging.ImageLockMode.WriteOnly
                    : System.Drawing.Imaging.ImageLockMode.ReadOnly,
                b.PixelFormat
            );
            try
            {
                if (write)
                    Marshal.Copy(data, 0, bits.Scan0, data.Length);
                else
                    Marshal.Copy(bits.Scan0, data, 0, data.Length);
            }
            finally
            {
                b.UnlockBits(bits);
            }
        }

        int lastPad = -1;

        public void Render(IntPtr bar, Rectangle r, Rectangle area, Color color, int padding)
        {
            if (busy)
                return;
            busy = true;
            try
            {
                if (!r.Contains(area) || r.Height < 16 || r.Height > 144 || IsHungAppWindow(bar))
                {
                    Hide();
                    return;
                }
                if (capture == null || capture.Size != r.Size)
                {
                    capture = Buffer(capture, r.Width, r.Height);
                    pixels = new int[r.Width * r.Height];
                }
                using (var g = Graphics.FromImage(capture))
                {
                    var dc = g.GetHdc();
                    bool ok;
                    try
                    {
                        ok = PrintWindow(bar, dc, 2);
                    }
                    finally
                    {
                        g.ReleaseHdc(dc);
                    }
                    if (!ok)
                    {
                        Hide();
                        return;
                    }
                }
                if (lastPad != padding || Size != area.Size)
                {
                    var inner = new Rectangle(1 - padding, 1, area.Width + padding * 2 - 2, area.Height - 2);
                    using (var path = FramePath(inner, inner.Height))
                        Region = new Region(path);
                    lastPad = padding;
                }
                Compose(capture, r, area, color);
            }
            finally
            {
                busy = false;
            }
        }

        void Compose(Bitmap frame, Rectangle r, Rectangle area, Color color)
        {
            if (pixels == null || pixels.Length != r.Width * r.Height)
                pixels = new int[r.Width * r.Height];
            Transfer(frame, pixels, false);
            int w = area.Width,
                h = area.Height,
                off = area.X - r.X;
            if (layer == null || layer.Size != area.Size)
            {
                layer = Buffer(layer, w, h);
                paint = new int[w * h];
            }
            int clear = key.ToArgb(),
                sum = 17,
                n = 0;
            for (int i = 0; i < paint.Length; i++)
                paint[i] = clear;
            for (int x = 0; x < w; )
            {
                int shade = pixels[off + x + r.Width * 3] & 0xffffff;
                int start = x++;
                if (shade < 0x080808 || shade > 0x808080 || shade % 0x10101 != 0)
                    continue;
                while (x < w && (pixels[off + x + r.Width * 3] & 0xffffff) == shade)
                    x++;
                if (x - start < h / 2 || x - start > h * 3)
                    continue;
                for (int y = 0; y < h; y++)
                {
                    int bg = (y == 1 || y == h - 2) ? Color.FromArgb(70, 80, 95).ToArgb() : color.ToArgb();
                    for (int j = start; j < x; j++)
                    {
                        if ((pixels[y * r.Width + off + j] & 0xffffff) != shade)
                            continue;
                        int index = y * w + j;
                        paint[index] = bg;
                        n++;
                        sum = unchecked(sum * 31 + index + bg);
                    }
                }
            }
            if (n == 0)
            {
                Hide();
                return;
            }
            if (!Visible || sum != lastHash || Bounds != area)
            {
                Transfer(layer, paint, true);
                lastHash = sum;
                Bounds = area;
                if (!Visible)
                    Show();
                Invalidate();
            }
        }
    }

    readonly TileMask tileMask = new TileMask();
    readonly TraySurface magnifier = new TraySurface(true, true),
        chip = new TraySurface(true),
        trayPlate = new TraySurface(false);
    bool groupTray = true,
        folded = false;
    IntPtr nativeTray;
    int trayRightInset,
        trayTop;

    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo
    {
        public int size,
            flags;
        public IntPtr active,
            focus,
            capture,
            menu,
            move,
            caret;
        public RECT caretRect;
    }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);

    [DllImport("user32.dll")]
    static extern bool IsChild(IntPtr parent, IntPtr child);

    bool trayFocused,
        overflowOpen;
    int trayRefresh;

    [DllImport("user32.dll")]
    static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);

    static bool OverflowVisible()
    {
        var popup = Child(zero, "NotifyIconOverflowWindow");
        return popup != zero && IsWindowVisible(popup);
    }

    void UpdateOverflow(bool visible)
    {
        if (overflowOpen == visible)
            return;
        overflowOpen = visible;
        trayRefresh = 3;
        if (visible && !folded)
            ReleaseClip();
    }

    void CheckTrayFocus()
    {
        if (!groupTray || nativeTray == zero)
            return;
        var g = new GuiInfo();
        g.size = Marshal.SizeOf(typeof(GuiInfo));
        if (!GetGUIThreadInfo(0, ref g))
            return;
        bool now = g.focus != zero && (g.focus == nativeTray || IsChild(nativeTray, g.focus));
        bool reveal = now && !trayFocused && folded;
        trayFocused = now;
        if (reveal)
            ToggleTray();
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int x, int y, int r, int b);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);

    [DllImport("user32.dll")]
    static extern int GetWindowRgn(IntPtr h, IntPtr region);

    readonly System.Windows.Forms.Timer tween = new System.Windows.Forms.Timer { Interval = 15 };
    readonly System.Diagnostics.Stopwatch elapsed = new System.Diagnostics.Stopwatch();
    double reveal,
        origin,
        duration;
    IntPtr clipped,
        originalRegion;
    int clipWidth = -1,
        clipHeight,
        clipEnd,
        clipButton,
        trayPin;

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRoundRectRgn(int x, int y, int r, int b, int w, int h);

    [DllImport("gdi32.dll")]
    static extern int CombineRgn(IntPtr dest, IntPtr one, IntPtr two, int mode);

    void ReleaseClip()
    {
        if (clipped != zero && IsWindow(clipped) && GetParent(clipped) == current)
        {
            if (SetWindowRgn(clipped, originalRegion, true) != 0)
                originalRegion = zero;
        }
        if (originalRegion != zero)
            DeleteObject(originalRegion);
        clipped = originalRegion = zero;
        clipWidth = -1;
    }

    void ClipTray(IntPtr h, int pixels, int height, int end, int button)
    {
        if (h != clipped)
        {
            ReleaseClip();
            clipped = h;
            originalRegion = CreateRectRgn(0, 0, 0, 0);
            if (GetWindowRgn(h, originalRegion) == 0)
            {
                DeleteObject(originalRegion);
                originalRegion = zero;
            }
        }
        if (pixels == clipWidth && height == clipHeight && end == clipEnd && button == clipButton)
            return;
        IntPtr region =
            pixels <= 3
                ? CreateRectRgn(0, 0, 0, 0)
                : CreateRoundRectRgn(-height, 2, pixels - 1, height - 1, height - 4, height - 4);
        if (region == zero)
            return;
        // Only the native Show Desktop strip is inset. Keep its original click handler.
        if (button >= 0 && button < end)
        {
            int inset = Math.Max(4, height / 5);
            IntPtr body = CreateRectRgn(0, 0, button, height);
            IntPtr strip = CreateRectRgn(button, inset, end, height - inset);
            if (body != zero && strip != zero)
            {
                CombineRgn(body, body, strip, 2);
                CombineRgn(region, region, body, 1);
            }
            if (body != zero)
                DeleteObject(body);
            if (strip != zero)
                DeleteObject(strip);
        }
        if (SetWindowRgn(h, region, true) == 0)
            DeleteObject(region);
        else
        {
            clipWidth = pixels;
            clipHeight = height;
            clipEnd = end;
            clipButton = button;
        }
    }

    void Animate()
    {
        if (updating)
            return;
        if (paused || savedEnd == 0 || current == zero || !IsWindow(current))
        {
            tween.Stop();
            ReleaseClip();
            return;
        }
        double u = Math.Min(1, elapsed.Elapsed.TotalMilliseconds / duration);
        double eased = u * u * (3 - 2 * u);
        reveal = origin + ((folded ? 0.0 : 1.0) - origin) * eased;
        if (u >= 1)
        {
            tween.Stop();
            reveal = folded ? 0 : 1;
        }
        ArrangeTray(current, savedBar, savedEnd, false);
        Stack();
    }

    int savedEnd;
    Rectangle savedBar;

    void ToggleTray()
    {
        if (paused || !groupTray)
            return;
        folded = !folded;
        origin = reveal;
        duration = 115 + 155 * Math.Abs((folded ? 0.0 : 1.0) - origin);
        elapsed.Restart();
        tween.Start();
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
            k.SetValue("TrayFolded", folded ? 1 : 0);
        cycle = 6;
    }

    void HideChip()
    {
        chip.Hide();
        trayPlate.Hide();
    }

    // The full-size task band extends under the relocated notification area.
    // Explorer can route hits there even with TrayNotifyWnd first in Z order.
    IntPtr bandWindow,
        bandOriginal;
    int bandLimit = -1,
        bandHeight;

    void ReleaseBand()
    {
        if (
            bandWindow != zero
            && IsWindow(bandWindow)
            && GetParent(bandWindow) == current
            && SetWindowRgn(bandWindow, bandOriginal, true) != 0
        )
            bandOriginal = zero;
        if (bandOriginal != zero)
            DeleteObject(bandOriginal);
        bandWindow = bandOriginal = zero;
        bandLimit = -1;
    }

    void LimitBand(IntPtr bar, int right)
    {
        var band = Child(bar, "ReBarWindow32");
        if (band != bandWindow)
            ReleaseBand();
        if (band == zero)
            return;
        var bounds = Rect(band);
        int limit = right - bounds.Left;
        if (limit <= 0 || limit >= bounds.Width || bounds.Height <= 0)
        {
            ReleaseBand();
            return;
        }
        if (bandWindow == zero)
        {
            bandOriginal = CreateRectRgn(0, 0, 0, 0);
            if (bandOriginal == zero)
                return;
            if (GetWindowRgn(band, bandOriginal) == 0)
            {
                DeleteObject(bandOriginal);
                bandOriginal = zero;
            }
            bandWindow = band;
        }
        if (limit == bandLimit && bounds.Height == bandHeight && trayRefresh == 0)
            return;
        var region = CreateRectRgn(0, 0, limit, bounds.Height);
        if (region == zero)
            return;
        if (
            (bandOriginal != zero && CombineRgn(region, region, bandOriginal, 1) == 0)
            || SetWindowRgn(band, region, true) == 0
        )
        {
            DeleteObject(region);
            return;
        }
        bandLimit = limit;
        bandHeight = bounds.Height;
    }

    void RestoreTray()
    {
        ReleaseBand();
        tween.Stop();
        ReleaseClip();
        reveal = folded ? 0 : 1;
        savedEnd = 0;
        trayFocused = false;
        trayPin = 0;
        HideChip();
        if (nativeTray != zero && IsWindow(nativeTray) && GetParent(nativeTray) == current)
        {
            var r = Rect(current);
            var tr = Rect(nativeTray);
            RestorePosition(nativeTray, current, Math.Max(0, r.Width - tr.Width - trayRightInset), trayTop);
        }
        nativeTray = zero;
    }

    void ArrangeTray(IntPtr bar, Rectangle r, int mainEnd, bool covered)
    {
        IntPtr h = Child(bar, "TrayNotifyWnd");
        if (!groupTray || h == zero || !IsWindowVisible(h))
        {
            RestoreTray();
            return;
        }
        var tr = Rect(h);
        if (tr.Width < 10 || tr.Height < 10)
        {
            RestoreTray();
            return;
        }
        if (nativeTray != h)
        {
            trayRightInset = Math.Max(0, r.Right - tr.Right);
            trayTop = tr.Top - r.Top;
            nativeTray = h;
        }
        savedBar = r;
        savedEnd = mainEnd;
        int d = r.Height,
            gap = Math.Max(8, d / 4),
            inset = Math.Max(3, d / 8);
        int start = mainEnd + gap,
            margin = Math.Max(10, d * 2 / 5);
        int trayX = start + d;
        if (trayX + tr.Width + margin > r.Right)
        {
            start = r.Right - tr.Width - d - margin;
            trayX = start + d;
        }
        if (start < mainEnd || start + d > r.Right)
        {
            RestoreTray();
            return;
        }
        // Keep the entire tray anchored even at zero reveal. Changing its X when
        // folded lets the shell paint a frame at its default right-hand position.
        int exposed = (int)Math.Round((tr.Width + margin) * reveal);
        trayPin = trayX - r.Left;
        LimitBand(bar, start);
        var strip = Child(h, "TrayShowDesktopButtonWClass");
        int button = strip == zero ? tr.Width : Rect(strip).Left - tr.Left;
        // Explorer owns the full notification area while its overflow popup is open.
        if (!folded && (overflowOpen || reveal >= 1))
            ReleaseClip();
        else
            ClipTray(h, exposed, tr.Height, tr.Width, button);
        if (tr.Left != trayX || GetWindow(h, 3) != zero)
            SetWindowPos(h, zero, trayPin, LocalTop(h), 0, 0, 0x4011);
        if (trayRefresh > 0)
        {
            trayRefresh--;
            RedrawWindow(h, zero, zero, 0x485); // invalidate, erase, frame and all children
        }
        if (covered)
        {
            HideChip();
            return;
        }
        chip.Turn(reveal);
        int shade = background ? alpha : 0;
        Color surface = colors[tint];
        if (shade > 0)
            trayPlate.Place(new Rectangle(start, r.Top, d + exposed, d), bar, surface, shade, folded);
        else
            trayPlate.Hide();
        chip.Place(
            new Rectangle(start + inset, r.Top + inset, d - 2 * inset, d - 2 * inset),
            bar,
            shade >= 80 ? surface : Color.FromArgb(28, 37, 51),
            Math.Max(72, shade),
            folded
        );
    }

    void Save()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(prefs))
        {
            k.SetValue("CenterIcons", centered ? 1 : 0);
            k.SetValue("GroupTray", groupTray ? 1 : 0);
            k.SetValue("ClearPanel", clearPanel ? 1 : 0);
            k.SetValue("Background", background ? 1 : 0);
            k.SetValue("Single", single ? 1 : 0);
            k.SetValue("Opacity", alpha);
            k.SetValue("Padding", pad);
            k.SetValue("ColorPalette", tint);
            k.SetValue("IconScale", iconScale);
        }
        chip.iconScale = iconScale;
        chip.Invalidate();
        quick.Invalidate();
        BackColor = colors[tint];
        Opacity = alpha / 100.0;
        if (!single)
            ShowSides();
        Tick();
    }

    delegate bool WindowVisitor(IntPtr h, IntPtr l);

    [DllImport("user32.dll")]
    static extern bool EnumWindows(WindowVisitor cb, IntPtr l);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr h);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out RECT rect, int size);

    readonly HashSet<IntPtr> fitted = new HashSet<IntPtr>();

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int index);

    void FitWindows(IntPtr monitor, RECT before, RECT after, bool restoring)
    {
        EnumWindows(
            delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h) || MonitorFromWindow(h, 0) != monitor)
                    return true;
                if (restoring && !fitted.Contains(h) && !IsZoomed(h))
                    return true;
                if ((GetWindowLong(h, -20) & 0x80) != 0 || h == Handle)
                    return true;
                RECT r,
                    f;
                if (!GetWindowRect(h, out r))
                    return true;
                if (DwmGetWindowAttribute(h, 9, out f, 16) != 0)
                    f = r;
                if (
                    !f.Equals(before)
                    && !r.Equals(before)
                    && !(
                        IsZoomed(h)
                        && Math.Abs(f.l - before.l) <= 2
                        && Math.Abs(f.r - before.r) <= 2
                        && Math.Abs(f.t - before.t) <= 2
                        && Math.Abs(f.b - before.b) <= 2
                    )
                )
                    return true;
                int x = r.l + after.l - before.l,
                    y = r.t + after.t - before.t;
                if (
                    SetWindowPos(
                        h,
                        IntPtr.Zero,
                        x,
                        y,
                        r.r + after.r - before.r - x,
                        r.b + after.b - before.b - y,
                        0x4014
                    ) && !restoring
                )
                    fitted.Add(h);
                return true;
            },
            IntPtr.Zero
        );
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MI
    {
        public int size;
        public RECT bounds,
            work;
        public int flags;
    }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);

    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr m, ref MI info);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint arg, ref RECT value, uint flags);

    struct Change
    {
        public RECT before,
            after;
        public IntPtr monitor;
    }

    readonly Dictionary<IntPtr, Change> changed = new Dictionary<IntPtr, Change>();

    static bool MonitorInfo(IntPtr side, out IntPtr m, out MI info)
    {
        m = MonitorFromWindow(side, 0);
        info = new MI();
        info.size = Marshal.SizeOf(typeof(MI));
        return m != IntPtr.Zero && GetMonitorInfo(m, ref info) && (info.flags & 1) == 0;
    }

    void Expand(IntPtr side)
    {
        MI info;
        IntPtr m;
        if (!MonitorInfo(side, out m, out info))
            return;
        RECT t;
        if (!GetWindowRect(side, out t))
            return;
        RECT b = info.bounds,
            w = info.work,
            next = w;
        if (t.l == b.l && t.r == b.r && t.t == w.b && t.b == b.b)
            next.b = b.b;
        else if (t.l == b.l && t.r == b.r && t.b == w.t && t.t == b.t)
            next.t = b.t;
        else if (t.t == b.t && t.b == b.b && t.l == w.r && t.r == b.r)
            next.r = b.r;
        else if (t.t == b.t && t.b == b.b && t.r == w.l && t.l == b.l)
            next.l = b.l;
        else
            return;
        if (!next.Equals(w) && SystemParametersInfo(47, 0, ref next, 0))
        {
            changed[side] = new Change
            {
                before = w,
                after = next,
                monitor = m,
            };
            FitWindows(m, w, next, false);
        }
    }

    void ResetAreas()
    {
        foreach (var item in changed)
        {
            MI info;
            IntPtr m;
            var change = item.Value;
            if (
                IsWindow(item.Key)
                && MonitorInfo(item.Key, out m, out info)
                && m == change.monitor
                && info.work.Equals(change.after)
            )
            {
                RECT t;
                if (!GetWindowRect(item.Key, out t))
                    continue;
                if (t.l < info.bounds.l || t.r > info.bounds.r || t.t < info.bounds.t || t.b > info.bounds.b)
                    continue;
                if (SystemParametersInfo(47, 0, ref change.before, 0))
                    FitWindows(m, change.after, change.before, true);
            }
        }
        changed.Clear();
        fitted.Clear();
    }

    void ShowSides()
    {
        foreach (var h in hidden)
            if (IsWindow(h) && GetClass(h) == "Shell_SecondaryTrayWnd")
                ShowWindowAsync(h, 4);
        foreach (var h in hidden)
            FlushShell(h);
        ResetAreas();
        hidden.Clear();
    }

    void Settings()
    {
        Go(0);
    }

    void Go(int index)
    {
        var main = panel as Home;
        if (main == null || main.IsDisposed)
        {
            main = new Home(this, index);
            panel = main;
            main.Show();
        }
        else
            main.SelectTab(index);
        if (!main.Visible)
            main.Show();
        main.WindowState = FormWindowState.Normal;
        main.BringToFront();
        main.Activate();
        SetForegroundWindow(main.Handle);
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    public Island(EventWaitHandle signal, EventWaitHandle show)
    {
        open = show;
        stop = signal;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        autoHideBar = Read("HideTaskbar", 0, 0, 1) != 0;
        centered = Read("CenterIcons", 1, 0, 1) != 0;
        background = Read("Background", 1, 0, 1) != 0;
        single = Read("Single", 1, 0, 1) != 0;
        clearPanel = Read("ClearPanel", 1, 0, 1) != 0;
        groupTray = Read("GroupTray", 1, 0, 1) != 0;
        folded = Read("TrayFolded", 0, 0, 1) != 0;
        reveal = folded ? 0 : 1;
        tween.Tick += delegate
        {
            Animate();
        };

        magnifier.Pressed += OpenSearch;
        chip.Pressed += ToggleTray;
        chip.MouseClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
                Settings();
        };
        alpha = Read("Opacity", 0, 0, 100);
        pad = Read("Padding", 13, 0, 50);
        tint = ReadTheme("Color", new[] { 0, 1, 2, 3, 4 });
        iconScale = Read("IconScale", 100, minScale, maxScale);
        chip.iconScale = iconScale;
        StartPosition = FormStartPosition.Manual;
        BackColor = colors[tint];
        Opacity = alpha / 100.0;
        var menu = new ContextMenuStrip();
        pause = new ToolStripMenuItem("Пауза") { CheckOnClick = true };
        pause.CheckedChanged += delegate
        {
            paused = pause.Checked;
            if (paused)
            {
                RestoreWindows();
            }
            else
            {
                searchCheck.Reset();
                AutoHideState(autoHideBar);
                Tick();
            }
        };
        var hideItem = menu.Items.Add(
            "Скрывать панель задач",
            null,
            delegate
            {
                ChangeAutoHide();
            }
        );
        menu.Opening += delegate
        {
            hideItem.Text = autoHideBar ? "Закрепить панель задач" : "Скрывать панель задач";
            hideItem.Enabled = !paused;
        };
        music = new Music(this);
        monitor = new PerfIsland(this);
        monitor.AddMenu(menu);
        menu.Items.Add(
            "Музыкальный плеер",
            null,
            delegate
            {
                Go(5);
            }
        );
        toolsHub = new ToolsHub();
        toolsHub.Init(this);
        menu.Items.Add(
            "Утилиты",
            null,
            delegate
            {
                Go(6);
            }
        );
        InitExtras();
        menu.Items.Add(
            "VPN",
            null,
            delegate
            {
                Go(2);
            }
        );
        menu.Items.Add(
            "Zapret",
            null,
            delegate
            {
                Go(3);
            }
        );
        menu.Items.Add(
            "Настройки панели",
            null,
            delegate
            {
                Settings();
            }
        );
        var mapItem = menu.Items.Add(
            "Мини-карта Tarkov",
            null,
            delegate
            {
                OpenRaidMap();
            }
        );
        menu.Opening += delegate
        {
            mapItem.Text =
                raidMap != null && !raidMap.IsDisposed && raidMap.Locked
                    ? "Разблокировать мини-карту Tarkov"
                    : "Мини-карта Tarkov";
        };
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(
            "Выйти и вернуть панель",
            null,
            delegate
            {
                Quit();
            }
        );
        tray.Icon = Logo();
        tray.Text = "All in Windows" + " • Панель по центру";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.DoubleClick += delegate
        {
            Settings();
        };
        autoUpdate = Read("AutoUpdate", 0, 0, 1) != 0;
        timer.Interval = Read("Economy", 0, 0, 1) != 0 ? 65 : 40;
        timer.Tick += Pulse;
        timer.Start();
        SetSearchIcon(true, true);
        searchCheck.Restart();
    }

    bool updating,
        topBand,
        shellOpen;

    static bool IsShellUI(IntPtr h)
    {
        uint pid;
        if (h == zero || GetWindowThreadProcessId(h, out pid) == 0)
            return false;
        try
        {
            using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
            {
                string n = p.ProcessName;
                return n == "StartMenuExperienceHost"
                    || n == "SearchApp"
                    || n == "SearchHost"
                    || n == "ShellExperienceHost";
            }
        }
        catch
        {
            return false;
        }
    }

    int cycle,
        lastTotal,
        pendingTotal;

    // Explorer accessibility calls cross process boundaries. Reuse widths between
    // shell changes, with a timed refresh for events Explorer doesn't deliver.
    readonly System.Diagnostics.Stopwatch spanAge = new System.Diagnostics.Stopwatch();
    Rectangle spanBox;
    int cachedSpan;

    int TaskWidth(IntPtr list, Rectangle box)
    {
        if (
            list == pinnedList
            && spanBox == box
            && pendingTotal == 0
            && spanAge.IsRunning
            && spanAge.ElapsedMilliseconds < (fullScreen ? 1800 : 800)
        )
            return cachedSpan;
        int w = Span(list, box);
        if (w > 0)
        {
            spanBox = box;
            cachedSpan = w;
            spanAge.Restart();
        }
        else
            spanAge.Reset();
        return w;
    }

    IntPtr focus;

    // Keep both backplates immediately below Explorer and both input/paint
    // surfaces immediately above it, including when a game covers Explorer.
    static void Behind(IntPtr window, IntPtr anchor)
    {
        if (GetWindow(anchor, 2) != window)
            SetWindowPos(window, anchor, 0, 0, 0, 0, 0x213);
    }

    static void Above(IntPtr window, IntPtr anchor)
    {
        bool raised = (GetWindowLong(anchor, -20) & 8) != 0;
        if (raised != ((GetWindowLong(window, -20) & 8) != 0))
            SetWindowPos(window, new IntPtr(raised ? -1 : -2), 0, 0, 0, 0, 0x213);
        IntPtr previous = GetWindow(anchor, 3);
        if (previous == window)
            return;
        if (previous == zero && (GetWindowLong(anchor, -20) & 8) != 0)
            previous = new IntPtr(-1);
        SetWindowPos(window, previous, 0, 0, 0, 0, 0x213);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);

    static string GetClass(IntPtr h)
    {
        var b = new System.Text.StringBuilder(64);
        return GetClassName(h, b, b.Capacity) == 0 ? "" : b.ToString();
    }

    static bool IsDesktopSurface(IntPtr h)
    {
        if (h == zero)
            return false;
        // Explorer owns several WorkerW windows. Their order changes on Win+D.
        var root = GetAncestor(h, 2);
        string kind = GetClass(root == zero ? h : root);
        return kind == "WorkerW" || kind == "Progman";
    }

    bool fullScreen;

    bool CoversScreen(IntPtr window)
    {
        if (window == zero || shellOpen || window == current || IsDesktopSurface(window))
            return false;
        if (IsIconic(window) || !IsWindowVisible(window))
            return false;
        var screen = Screen.FromHandle(current);
        if (Screen.FromHandle(window).DeviceName != screen.DeviceName)
            return false;
        RECT frame;
        var visible =
            DwmGetWindowAttribute(window, 9, out frame, 16) == 0
                ? Rectangle.FromLTRB(frame.l, frame.t, frame.r, frame.b)
                : Rect(window);
        // Invisible resize borders of a maximized window can extend beyond the monitor.
        bool caption = (GetWindowLong(window, -16) & 0x00c00000) == 0x00c00000;
        if (IsZoomed(window) && caption)
            return false;
        return visible.Contains(screen.Bounds);
    }

    Rectangle lastQuickBar;
    int lastQuickRight;

    void PlaceQuick(Rectangle bar, int right)
    {
        lastQuickBar = bar;
        lastQuickRight = right;
        if (fullScreen)
        {
            quick.Hide();
            return;
        }
        quick.Place(bar, right);
    }

    void Stack()
    {
        if (current == zero || !IsWindow(current) || paused)
            return;
        IntPtr anchor = current;
        if (Visible)
        {
            Behind(Handle, anchor);
            anchor = Handle;
        }
        if (trayPlate.Visible)
            Behind(trayPlate.Handle, anchor);
        anchor = current;
        if (chip.Visible)
        {
            if (shellOpen && (GetWindowLong(chip.Handle, -20) & 8) == 0)
                SetWindowPos(chip.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213);
            else if (!shellOpen || topBand)
                Above(chip.Handle, anchor);
            anchor = chip.Handle;
        }
        if (fullScreen)
            quick.Hide();
        else if (quick.Visible)
        {
            if (IsIconic(quick.Handle))
                ShowWindowAsync(quick.Handle, 4);
            else if (!IsWindowVisible(quick.Handle))
                ShowWindowAsync(quick.Handle, 8);
            if (shellOpen && !topBand)
            {
                if ((GetWindowLong(quick.Handle, -20) & 8) == 0)
                    SetWindowPos(quick.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213);
            }
            else
                Above(quick.Handle, anchor);
            anchor = quick.Handle;
        }
        if (tileMask.Visible)
        {
            Above(tileMask.Handle, anchor);
            anchor = tileMask.Handle;
        }
        if (magnifier.Visible)
        {
            if (shellOpen && !topBand)
                SetWindowPos(magnifier.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x213);
            else
                Above(magnifier.Handle, anchor);
        }
    }

    delegate void LocationEvent(
        IntPtr hook,
        uint code,
        IntPtr hwnd,
        int obj,
        int child,
        uint thread,
        uint time
    );

    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(
        uint first,
        uint last,
        IntPtr module,
        LocationEvent handler,
        uint process,
        uint thread,
        uint flags
    );

    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    LocationEvent locationHandler;
    IntPtr locationHook,
        pinnedList,
        listParent;
    int listX,
        barWidth;
    readonly List<IntPtr> prefixButtons = new List<IntPtr>();
    readonly Dictionary<IntPtr, int> pinnedPrefix = new Dictionary<IntPtr, int>();

    void PinGroup(IntPtr list, int x, int prefix, int width)
    {
        pinnedList = list;
        listParent = GetParent(list);
        listX = x + prefix;
        barWidth = width;
        pinnedPrefix.Clear();
        glassX = -1;
        foreach (var button in prefixButtons)
        {
            if (collapsed.Contains(button))
            {
                pinnedPrefix[button] = -Rect(button).Width - 8;
                if (button == wideSearch)
                {
                    glassX = x;
                    x += glassWidth;
                }
                continue;
            }
            pinnedPrefix[button] = x;
            x += Rect(button).Width;
        }
        if (locationHook != zero)
            return;
        uint pid;
        uint tid = GetWindowThreadProcessId(current, out pid);
        if (tid == 0 || pid == 0)
            return;
        locationHandler = OnLocation;
        // Only observe window location changes on Explorer's taskbar thread.
        locationHook = SetWinEventHook(0x800B, 0x800B, zero, locationHandler, pid, tid, 2);
    }

    void OnLocation(IntPtr hook, uint code, IntPtr h, int obj, int child, uint thread, uint time)
    {
        if (hook != locationHook || paused || updating || h == zero || obj != 0 || child != 0)
            return;
        if (autoHideBar && slide != null && pinnedPrefix.ContainsKey(h))
        {
            AlignOne(h, current, Rect(current).Left + pinnedPrefix[h]);
            return;
        }
        if (autoHideBar && (h == current || slide != null))
        {
            if (!FollowBar())
                AlignGroup();
            return;
        }
        if (h == pinnedList || h == listParent)
            spanAge.Reset();
        if (h == nativeTray && trayPin > 0)
            AlignOne(h, current, Rect(current).Left + trayPin);
        if (prefixRegions.ContainsKey(h))
            MaskPrefix(h);
        if (pinnedPrefix.ContainsKey(h) || h == pinnedList || h == listParent)
            AlignGroup();
    }

    void AlignGroup()
    {
        if (pinnedList == zero || current == zero || !IsWindowVisible(current))
            return;
        var r = Rect(current);
        if (r.Width != barWidth || r.Height < 10)
            return;
        if (nativeTray != zero && trayPin > 0)
            AlignOne(nativeTray, current, r.Left + trayPin);
        foreach (var button in pinnedPrefix)
            AlignOne(button.Key, current, r.Left + button.Value);
        AlignOne(pinnedList, listParent, r.Left + listX);
    }

    [DllImport("user32.dll")]
    static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point point, uint count);

    static int LocalTop(IntPtr h)
    {
        var pt = Point.Empty;
        MapWindowPoints(h, GetParent(h), ref pt, 1);
        return pt.Y;
    }

    static void AlignOne(IntPtr h, IntPtr parent, int x)
    {
        if (h == zero || !IsWindowVisible(h) || GetParent(h) != parent)
            return;
        var bounds = Rect(h);
        if (bounds.Left == x || bounds.Width <= 0)
            return;
        var p = Rect(parent);
        if (x < p.Right && (x >= p.Left || x + bounds.Width <= p.Left))
            SetWindowPos(h, zero, x - p.Left, LocalTop(h), 0, 0, 0x4015);
    }

#if WINTOOL_TEST
    static readonly string searchSettings = prefs + @"\SearchTest";
#else
    const string searchSettings = @"Software\Microsoft\Windows\CurrentVersion\Search";
#endif
    const string searchMode = "SearchboxTaskbarMode",
        savedSearch = "OriginalSearchMode";

    static void SetSearchIcon(bool enable, bool refresh = false)
    {
        try
        {
            using (var settings = Registry.CurrentUser.CreateSubKey(searchSettings))
            using (var saved = Registry.CurrentUser.CreateSubKey(prefs))
            {
                object old = settings.GetValue(searchMode),
                    backup = saved.GetValue(savedSearch);
                if (enable)
                {
                    if (old != null && !(old is int))
                        return;
                    if (backup == null)
                        saved.SetValue(savedSearch, old ?? -1);
                    if (!Object.Equals(old, 1))
                        settings.SetValue(searchMode, 1, RegistryValueKind.DWord);
                    else if (!refresh)
                        return;
                }
                else
                {
                    if (!(backup is int))
                        return;
                    if (Object.Equals(old, backup))
                    {
                        saved.DeleteValue(savedSearch, false);
                        return;
                    }
                    if ((int)backup == -1)
                        settings.DeleteValue(searchMode, false);
                    else
                        settings.SetValue(searchMode, backup, RegistryValueKind.DWord);
                    saved.DeleteValue(savedSearch, false);
                }
            }
#if !WINTOOL_TEST
            var bar = Child(zero, "Shell_TrayWnd");
            if (bar != zero)
            {
                foreach (string section in new[] { searchSettings, "TraySettings" })
                {
                    IntPtr result,
                        topic = Marshal.StringToHGlobalUni(section);
                    try
                    {
                        NotifySearch(bar, 0x1a, zero, topic, 2, 350, out result);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(topic);
                    }
                }
            }
#endif
        }
        catch (UnauthorizedAccessException) { }
        catch (System.IO.IOException) { }
        catch (System.Security.SecurityException) { }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
    static extern IntPtr NotifySearch(
        IntPtr h,
        uint msg,
        IntPtr w,
        IntPtr l,
        uint flags,
        uint timeout,
        out IntPtr result
    );

    readonly System.Diagnostics.Stopwatch searchCheck = new System.Diagnostics.Stopwatch();

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    bool holdingGroup;
    int settleGroup;

    bool HoldLayout()
    {
        if (
            pinnedList == zero
            || !IsWindow(pinnedList)
            || !IsWindowVisible(current)
            || Rect(current).Width != barWidth
        )
        {
            holdingGroup = false;
            settleGroup = 0;
            return false;
        }
        if (GetAsyncKeyState(SystemInformation.MouseButtonsSwapped ? 2 : 1) < 0)
        {
            if (!holdingGroup && Rect(current).Contains(Control.MousePosition))
                holdingGroup = true;
        }
        else if (holdingGroup)
        {
            holdingGroup = false;
            settleGroup = 4;
            spanAge.Reset();
            cycle = 8;
        }
        if (holdingGroup)
            return true;
        if (settleGroup <= 0)
            return false;
        settleGroup--;
        return true;
    }

    void Pulse(object sender, EventArgs e)
    {
        if (updating)
            return;
        if (stop.WaitOne(0))
        {
            Quit();
            return;
        }
        UpdatePulse();
        monitor.UpdateFrame();
        ExtrasTick();
        if (open.WaitOne(0))
            Settings();
        if (paused)
            return;

        if (FollowBar())
            return;
        if (!searchCheck.IsRunning || searchCheck.ElapsedMilliseconds >= (wideSearch == zero ? 15000 : 3000))
        {
            SetSearchIcon(true, wideSearch != zero);
            searchCheck.Restart();
        }
        CenterNativeStart();
        StyleSearch();
        if (HoldLayout())
        {
            AlignGroup();
            return;
        }
        if (folded || trayFocused || cycle == 0)
            CheckTrayFocus();
        if (shellOpen || locationHook == zero || cycle == 0)
            AlignGroup();
        IntPtr active = GetForegroundWindow();
        bool top = current != zero && (GetWindowLong(current, -20) & 8) != 0;
        bool popup = groupTray && OverflowVisible();
        bool change = top != topBand || active != focus || popup != overflowOpen;
        UpdateOverflow(popup);
        if (change)
        {
            spanAge.Reset();
            shellOpen = popup || IsShellUI(active);
            if (current != zero && IsWindow(current))
                ClearPanel(current);
        }
        topBand = top;
        focus = active;
        if (
            change
            || trayRefresh > 0
            || ++cycle >= (shellOpen ? 3 : 8)
            || pendingTotal != 0
            || !IsWindow(current)
        )
        {
            cycle = 0;
            Tick();
        }
        else if (shellOpen || cycle % 4 == 0)
            Stack();
    }

    void MoveButton(IntPtr h, Rectangle parent, int left)
    {
        var r = Rect(h);
        int old = r.Left - parent.Left;
        RememberButton(h);
        if (old != left)
            SetWindowPos(h, zero, left, LocalTop(h), 0, 0, 0x4015);
    }

    public void Restore()
    {
        RestoreStart();
        slide = null;
        lastBarY = int.MinValue;
        if (locationHook != zero)
        {
            UnhookWinEvent(locationHook);
            locationHook = zero;
        }
        foreach (var h in new List<IntPtr>(prefixRegions.Keys))
            ReleasePrefixMask(h);
        magnifier.Hide();
        collapsed.Clear();
        wideSearch = zero;
        glassX = -1;
        pinnedPrefix.Clear();
        prefixButtons.Clear();
        pinnedList = listParent = zero;
        lastQuickBar = Rectangle.Empty;
        spanAge.Reset();
        pendingTotal = lastTotal = 0;
        searchIsland = Rectangle.Empty;
        quick.Hide();
        tileMask.Hide();
        RestoreTray();
        Hide();
        ResetPanel();
        ShowSides();
        RestoreButtons();
        FlushShell(current);
        if (current != zero && IsWindow(current))
        {
            RedrawWindow(current, zero, zero, 0x485);
            FlushShell(current);
        }
        DisableFolders();
    }

    bool exiting;

    void RestoreWindows()
    {
        var bar = current;
        try
        {
            Restore();
        }
        finally
        {
            AutoHideState(false);
            SetSearchIcon(false);
#if !WINTOOL_TEST
            // Search settings can recreate Start. Reacquire it after shell layout.
            for (int i = 0; i < 4 && bar != zero && bar == Child(zero, "Shell_TrayWnd"); i++)
            {
                if (i > 0)
                    System.Threading.Thread.Sleep(60);
                var r = Rect(bar);
                if (r.Width <= r.Height || r.Height < 10)
                    break;
                var start = Child(bar, "Start");
                if (start == zero)
                    continue;
                var button = Rect(start);
                if (button.Width <= 0)
                    continue;
                if (button.Left == r.Left)
                {
                    if (i > 0)
                        break;
                    continue;
                }
                RestorePosition(start, bar, 0, button.Top - r.Top);
                FlushShell(bar);
                RedrawWindow(bar, zero, zero, 0x485);
            }
#endif
        }
    }

    void PrepareExit()
    {
        if (exiting)
            return;
        exiting = true;
        paused = true;
        timer.Stop();
        tween.Stop();
        RestoreWindows();
    }

    public void Quit()
    {
        PrepareExit();
        Application.ExitThread();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && e.CloseReason != CloseReason.WindowsShutDown)
            PrepareExit();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x16 && m.WParam != zero)
            PrepareExit();
        base.WndProc(ref m);
    }

    public void Finish()
    {
        PrepareExit();
        if (raidMap != null)
            raidMap.Dispose();
        toolsHub.Dispose();
        StopExtras();
        tween.Dispose();
        music.Dispose();
        monitor.Shutdown();
        magnifier.Dispose();
        chip.Dispose();
        trayPlate.Dispose();
        tileMask.Dispose();
        tray.Visible = false;
        tray.Icon.Dispose();
        tray.Dispose();
        Dispose();
    }

    void Tick()
    {
        if (paused || updating)
            return;
        updating = true;
        try
        {
            Arrange();
        }
        catch (COMException) { }
        catch (InvalidCastException) { }
        finally
        {
            Stack();
            updating = false;
        }
    }

    static int FitSingleScreen(
        int left,
        Rectangle bar,
        int width,
        int reserve,
        int trayWidth,
        int padding,
        bool grouped
    )
    {
        int right = bar.Right - trayWidth - padding;
        if (grouped)
            right -= bar.Height + Math.Max(10, bar.Height * 2 / 5) + Math.Max(8, bar.Height / 4);
        return Math.Min(left, Math.Max(bar.Left + reserve, right - width));
    }

    static int GroupLeft(Rectangle bar, Rectangle parent, int prefix, int width, int reserve, bool center)
    {
        int minimum = Math.Max(bar.Left, parent.Left - prefix);
        int limit = Math.Max(minimum, parent.Right - prefix - width);
        int preferred = center ? bar.Left + (bar.Width - prefix - width + 1) / 2 : minimum;
        return Math.Min(limit, Math.Max(preferred, Math.Max(minimum, bar.Left + reserve)));
    }

    // Search, Task View and Cortana can all be separate TrayButton windows.
    // Order by the original coordinates, never by the changing shell Z order.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr h, System.Text.StringBuilder text, int count);

    [DllImport("user32.dll")]
    static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    static void OpenSearch()
    {
        keybd_event(0x5b, 0, 1, UIntPtr.Zero);
        keybd_event(0x53, 0, 0, UIntPtr.Zero);
        keybd_event(0x53, 0, 2, UIntPtr.Zero);
        keybd_event(0x5b, 0, 3, UIntPtr.Zero);
    }

    // Start can put the native controls back in view before the task list
    // has a measurable width. Keep their original regions until restore.
    readonly Dictionary<IntPtr, IntPtr> prefixRegions = new Dictionary<IntPtr, IntPtr>();

    void ReleasePrefixMask(IntPtr h)
    {
        IntPtr saved;
        if (!prefixRegions.TryGetValue(h, out saved))
            return;
        if (IsWindow(h) && GetParent(h) == current && SetWindowRgn(h, saved, true) != 0)
            saved = zero;
        if (saved != zero)
            DeleteObject(saved);
        prefixRegions.Remove(h);
    }

    void MaskPrefix(IntPtr h)
    {
        if (!IsWindow(h) || GetParent(h) != current)
            return;
        var empty = CreateRectRgn(0, 0, 0, 0);
        if (empty == zero)
            return;
        int kind = GetWindowRgn(h, empty);
        if (kind == 1)
        {
            DeleteObject(empty);
            return;
        }
        if (!prefixRegions.ContainsKey(h))
        {
            prefixRegions[h] = kind == 0 ? zero : empty;
            if (kind != 0)
                empty = CreateRectRgn(0, 0, 0, 0);
        }
        else if (kind != 0)
        {
            DeleteObject(empty);
            empty = CreateRectRgn(0, 0, 0, 0);
        }
        if (empty != zero && SetWindowRgn(h, empty, true) == 0)
            DeleteObject(empty);
    }

    void SyncPrefixMasks()
    {
        foreach (var h in new List<IntPtr>(prefixRegions.Keys))
            if (!IsWindow(h) || GetParent(h) != current || (IsWindowVisible(h) && !collapsed.Contains(h)))
                ReleasePrefixMask(h);
        foreach (var h in collapsed)
            MaskPrefix(h);
    }

    readonly HashSet<IntPtr> collapsed = new HashSet<IntPtr>();
    IntPtr wideSearch;
    int glassX = -1,
        glassWidth,
        removedWidth;

    static int PrefixMode(string cls, string name, int width, int unit)
    {
        if (
            cls == "TaskViewButton"
            || name.StartsWith("Представление задач", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Просмотр задач", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Task View", StringComparison.OrdinalIgnoreCase)
        )
            return 2;
        if (
            width > unit * 2
            && (
                cls == "SearchPane"
                || cls == "Windows.UI.Input.InputSite.WindowClass"
                || cls == "Windows.UI.Composition.DesktopWindowContentBridge"
                || cls == "TrayButton"
                || cls == "TrayDummySearchControl"
                || cls == "SearchBox"
                || cls == "SearchBoxControl"
                || name.StartsWith("Поиск", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Search", StringComparison.OrdinalIgnoreCase)
            )
        )
            return 1;
        return 0;
    }

    int CompactPrefix(int width, int height)
    {
        collapsed.Clear();
        wideSearch = zero;
        removedWidth = 0;
        glassWidth = height * 6 / 5;
        foreach (var h in prefixButtons)
        {
            string cls = GetClass(h);
            if (cls == "Start")
            {
                glassWidth = Rect(h).Width;
                continue;
            }
            var title = new System.Text.StringBuilder(128);
            GetWindowText(h, title, title.Capacity);
            int size = Rect(h).Width;
            int mode = PrefixMode(cls, title.ToString(), size, height);
            if (mode == 0 && prefixRegions.ContainsKey(h) && title.Length == 0 && size > height * 2)
                mode = 1;
            if (mode == 0)
                continue;
            collapsed.Add(h);
            removedWidth += size;
            if (mode == 1 && wideSearch == zero)
                wideSearch = h;
        }
        if (wideSearch != zero)
            removedWidth -= glassWidth;
        return width - removedWidth;
    }

    void PlaceSearch(Rectangle r, IntPtr bar)
    {
        if (glassX < 0 || (fullScreen && !shellOpen) || !IsWindowVisible(wideSearch))
        {
            magnifier.Hide();
            return;
        }
        int size = Math.Min(glassWidth, r.Height) - Math.Max(4, r.Height / 6);
        magnifier.iconScale = iconScale;
        magnifier.Place(
            new Rectangle(
                r.Left + glassX + (glassWidth - size) / 2,
                r.Top + (r.Height - size) / 2,
                size,
                size
            ),
            bar,
            BackColor,
            background ? Math.Max(65, alpha) : 65,
            false
        );
    }

    int ReadPrefix(IntPtr bar, Rectangle r, int boundary)
    {
        prefixButtons.Clear();
        int width = 0;
        for (var h = GetWindow(bar, 5); h != zero; h = GetWindow(h, 2))
        {
            if (!IsWindowVisible(h))
                continue;
            var bounds = Rect(h);
            if (bounds.Width <= 0 || bounds.Height <= 0)
                continue;
            string cls = GetClass(h);
            if (cls == "ReBarWindow32" || cls == "TrayNotifyWnd" || cls == "DynamicContent2")
                continue;
            bool known =
                cls == "SearchPane"
                || cls == "Windows.UI.Input.InputSite.WindowClass"
                || cls == "Windows.UI.Composition.DesktopWindowContentBridge"
                || cls == "Start"
                || cls == "TrayButton"
                || cls == "SearchBox"
                || cls == "SearchBoxControl"
                || cls == "TrayDummySearchControl"
                || cls == "CortanaButton";
            if (
                !known
                && !pinnedPrefix.ContainsKey(h)
                && (bounds.Left < r.Left || bounds.Right > boundary + 2 || bounds.Height < r.Height / 2)
            )
                continue;
            RememberButton(h);
            if (!offsets.ContainsKey(h))
                continue;
            prefixButtons.Add(h);
            width += bounds.Width;
        }
        prefixButtons.Sort(
            delegate(IntPtr first, IntPtr second)
            {
                return offsets[first].x.CompareTo(offsets[second].x);
            }
        );
        return width;
    }

    void Arrange()
    {
        var bar = Child(zero, "Shell_TrayWnd");
        if (bar != current)
        {
            if (current != zero)
                Restore();
            current = bar;
            lastBarY = int.MinValue;
            if (bar != zero)
            {
                SetSearchIcon(true, true);
                AutoHideState(autoHideBar);
            }
        }
        fullScreen = CoversScreen(GetForegroundWindow());
        if (bar == zero || !IsWindowVisible(bar))
        {
            quick.Hide();
            magnifier.Hide();

            HideChip();
            tileMask.Hide();
            Hide();
            return;
        }
        var r = Rect(bar);
        var screen = Screen.FromHandle(bar).Bounds;
        if (autoHideBar && FollowBar())
            return;
        if (r.Width < r.Height || r.Height < 10 || r.Bottom > screen.Bottom + 2)
        {
            quick.Hide();
            magnifier.Hide();

            HideChip();
            tileMask.Hide();
            Hide();
            return;
        }
        // Explorer can report an empty button list during activation. Restore immediately.
        if (!fullScreen && !quick.Visible && lastQuickBar == r)
            quick.Place(r, lastQuickRight);
        ClearPanel(bar);
        var rebar = Child(bar, "ReBarWindow32");
        if (rebar == zero)
            return;
        var sw = Child(rebar, "MSTaskSwWClass");
        if (sw == zero)
            return;
        var list = Child(sw, "MSTaskListWClass");
        if (list == zero)
            return;
        var parent = Rect(sw);
        var box = Rect(list);
        int originalWidth = ReadPrefix(bar, r, parent.Left);
        int prefix = CompactPrefix(originalWidth, r.Height);
        SyncPrefixMasks();
        if (shellOpen)
            AlignGroup();
        int width = TaskWidth(list, box);
        if (width <= 0 || width > parent.Width || Rect(list) != box)
        {
            if (wideSearch != zero && glassX >= 0)
                PlaceSearch(r, bar);

            return;
        }
        bool nativeStrip = parent.Left - r.Left > originalWidth + 4 && collapsed.Count == 0;
        if (nativeStrip && pinnedPrefix.Count > 0 && pinnedList == list && barWidth == r.Width)
        {
            // During a reorder the rebar can momentarily move to the right.
            // Keep the established prefix instead of restoring Explorer's origin.
            AlignGroup();
            if (prefixButtons.Count == 0)
                return;
            nativeStrip = false;
        }
        if (nativeStrip)
        {
            prefixButtons.Clear();
            prefix = 0;
        }
        int total = prefix + width;
        if (total != lastTotal && lastTotal > 0 && pendingTotal != total)
        {
            pendingTotal = total;
            return;
        }
        pendingTotal = 0;
        lastTotal = total;
        int islandPad = pad + 5;
        int gap = (background && alpha > 0 ? islandPad : 6) + Math.Max(8, r.Height / 4);
        int links = quick.RequiredWidth(r.Height);
        int reserve = links == 0 ? (background ? islandPad : 0) : links + gap + 4;
        if (nativeStrip)
            reserve += parent.Left - r.Left;
        int left = GroupLeft(r, parent, prefix, width, reserve, centered);
        bool oneScreen = SystemInformation.MonitorCount == 1;
        if (oneScreen)
        {
            var trayWindow = Child(bar, "TrayNotifyWnd");
            if (trayWindow != zero && IsWindowVisible(trayWindow))
            {
                int tw = Rect(trayWindow).Width;
                int compact =
                    links == 0
                        ? reserve
                        : quick.MinimumSlot(r.Height) + gap + 4 + (nativeStrip ? parent.Left - r.Left : 0);
                left = FitSingleScreen(left, r, total, compact, tw, islandPad, groupTray);
            }
        }
        int pos = Math.Max(0, left + prefix - parent.Left);
        if (pos == 0)
            left = parent.Left - prefix;
        RememberButton(list);
        // The same midpoint as the painted island, including when its background is off.
        searchIsland = new Rectangle(left, r.Top, total, r.Height);
        PinGroup(list, left - r.Left, prefix, r.Width);
        MoveButton(list, parent, pos);
        foreach (var button in pinnedPrefix)
            MoveButton(button.Key, r, button.Value);
        PlaceSearch(r, bar);

        if (single && !oneScreen)
            for (
                IntPtr side = zero;
                (side = FindWindowEx(zero, side, "Shell_SecondaryTrayWnd", null)) != zero;

            )
            {
                if (IsWindowVisible(side))
                {
                    hidden.Add(side);
                    ShowWindowAsync(side, 0);
                }
                if (hidden.Contains(side) && !IsWindowVisible(side))
                    Expand(side);
            }
        var slot = r;
        if (nativeStrip)
        {
            slot.X = parent.Left;
            slot.Width = r.Right - slot.X;
        }
        PlaceQuick(slot, left - gap);
        ArrangeTray(bar, r, left + total + (background && alpha > 0 ? islandPad : 6), false);
        if (!background || alpha == 0)
        {
            tileMask.Hide();
            Hide();
            return;
        }
        if (
            !overflowOpen
            && !fullScreen
            && (alpha == 100 || shellOpen)
            && clearPanel
            && topBand
            && !SystemInformation.HighContrast
        )
            tileMask.Render(bar, r, new Rectangle(left, r.Top, total, r.Height), BackColor, islandPad);
        else
            tileMask.Hide();

        var target = new Rectangle(left - islandPad, r.Top, total + 2 * islandPad, r.Height);
        if (Bounds != target || !Visible)
        {
            Bounds = target;
            ShapeIsland(this, Height);
            if (!Visible)
                Show();
            Invalidate();
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        if (args.Length == 1 && args[0] == "--refresh-folder-icons")
        {
            RefreshFolderIcons();
            return;
        }
        if (args.Length == 2 && args[0] == "--fps")
        {
            FrameReader(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--stop-zapret")
        {
            try
            {
                StopZapret(args[1]);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, NameApp);
            }
            return;
        }
        if (args.Length > 0 && (args[0] == "--uninstall" || args[0] == "--stop"))
        {
            if (!StopAndWait(stopName, 15000))
            {
                Environment.ExitCode = 1;
                return;
            }
            if (args[0] == "--uninstall")
                CleanRemoval();
            return;
        }
        bool created;
        using (var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WinTool.Session.Open"))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, stopName, out created))
        {
            if (!created)
            {
                if (args.Length == 0)
                    open.Set();
                return;
            }
            try
            {
                using (var resource = typeof(Island).Assembly.GetManifestResourceStream("WinTool.Banner"))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    if (
                        BitConverter.ToString(sha.ComputeHash(resource)).Replace("-", "")
                        != "71A12A1CFBF533C6D767B6AA6050A80DD229CABEF4B2D27A30DA47B05545B1C2"
                    )
                        throw new InvalidOperationException();
                }
            }
            catch
            {
                MessageBox.Show("Повреждены ресурсы WinTool. Установите исходную сборку Lorin.", NameApp);
                return;
            }
            Application.EnableVisualStyles();
            var app = new Island(signal, open);
            if (args.Length == 0)
                open.Set();
            try
            {
                if (args.Length > 0 && args[0] == "--start-fps")
                    app.monitor.side.ToggleFrames();
                Application.Run();
            }
            finally
            {
                app.Finish();
                if (app.resetOnExit)
                    CleanRemoval();
            }
        }
    }
}
