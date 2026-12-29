using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

partial class Island
{
    static void MeterSurface(Graphics g, Rectangle bounds, Color shade)
    {
        using (var fill = new LinearGradientBrush(bounds, ControlPaint.Light(shade, .08f), shade, 85f))
            g.FillRectangle(fill, bounds);
    }

    static void MeterChevron(Graphics g, int x, int y, int d, int stroke, bool reverse)
    {
        using (var p = new Pen(Color.FromArgb(222, 225, 230, 245), Math.Max(1.6f, stroke)))
        {
            p.LineJoin = LineJoin.Round;
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLines(
                p,
                new[] { new Point(x, y - d), new Point(x + (reverse ? -d : d), y), new Point(x, y + d) }
            );
        }
    }

    // These two windows need WS_EX_LAYERED even at 100% for click-through.
    // WinForms skips initializing a fully opaque layer, leaving it invisible.
    [DllImport("user32.dll")]
    static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);

    static void SetMeterAlpha(IntPtr h, int percent)
    {
        SetLayeredWindowAttributes(h, 0, (byte)((percent * 255 + 50) / 100), 2);
    }

    sealed class Meter : IDisposable
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public uint length,
                load;
            public ulong total,
                avail,
                a,
                b,
                c,
                d,
                e;
        }

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Mem m);

        [DllImport("pdh.dll")]
        static extern uint PdhOpenQueryW(IntPtr source, IntPtr data, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr data, out IntPtr counter);

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterArrayW(
            IntPtr counter,
            uint flags,
            ref uint bytes,
            out uint count,
            IntPtr buffer
        );

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        [StructLayout(LayoutKind.Sequential)]
        struct Value
        {
            public uint status;
            public double value;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Item
        {
            public IntPtr name;
            public Value data;
        }

        IntPtr query,
            gpu,
            disk;
        long lastTotal,
            lastIdle;

        public Meter()
        {
            if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) == 0)
            {
                PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
                PdhAddEnglishCounterW(query, @"\PhysicalDisk(*)\% Idle Time", IntPtr.Zero, out disk);
            }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero)
                PdhCloseQuery(query);
            query = IntPtr.Zero;
        }

        static double Clamp(double x)
        {
            return Math.Max(0, Math.Min(100, x));
        }

        double Use(IntPtr counter, bool graphics)
        {
            if (counter == IntPtr.Zero)
                return -1;
            uint size = 0,
                count;
            PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, IntPtr.Zero);
            if (size == 0 || size > 16777216)
                return -1;
            var ptr = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out count, ptr) != 0)
                    return -1;
                int step = Marshal.SizeOf(typeof(Item));
                var engines = new Dictionary<string, double>();
                double max = -1;
                for (int n = 0; n < count && (n + 1) * step <= size; n++)
                {
                    Item item = (Item)Marshal.PtrToStructure(IntPtr.Add(ptr, n * step), typeof(Item));
                    if (item.data.status > 1 || double.IsNaN(item.data.value))
                        continue;
                    if (graphics && item.data.value == 0)
                    {
                        max = Math.Max(max, 0);
                        continue;
                    }
                    string name = Marshal.PtrToStringUni(item.name);
                    if (String.IsNullOrEmpty(name))
                        continue;
                    if (graphics)
                    {
                        int idx = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                        if (idx < 0)
                            continue;
                        int suffix = name.IndexOf('#', idx);
                        string key = suffix < 0 ? name.Substring(idx) : name.Substring(idx, suffix - idx);
                        double prev;
                        engines.TryGetValue(key, out prev);
                        double now = prev + item.data.value;
                        engines[key] = now;
                        max = Math.Max(max, Clamp(now));
                    }
                    else if (name.StartsWith("0 ", StringComparison.Ordinal) || name == "0")
                        max = Clamp(100 - item.data.value);
                }
                return max;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public double[] ReadAll()
        {
            var v = new double[] { -1, -1, -1, -1 };
            long idle,
                kernel,
                user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (lastTotal > 0 && total > lastTotal)
                    v[0] = Clamp(100.0 * (1 - (idle - lastIdle) / (double)(total - lastTotal)));
                lastIdle = idle;
                lastTotal = total;
            }
            Mem m = new Mem();
            m.length = (uint)Marshal.SizeOf(typeof(Mem));
            if (GlobalMemoryStatusEx(ref m) && m.total != 0)
                v[2] = Clamp(100.0 * (m.total - m.avail) / m.total);
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                v[1] = Use(gpu, true);
                v[3] = Use(disk, false);
            }
            return v;
        }
    }

    PerfIsland monitor;

    // One bounded history per widget. Consume both arrays before plotting the next metric.
    sealed class MeterHistory
    {
        public const int Limit = 36;
        readonly double[][] samples = new double[Limit][];
        int next,
            size;
        readonly PointF[][] buffers = new PointF[Limit + 3][];

        PointF[] Buffer(int length)
        {
            return buffers[length] ?? (buffers[length] = new PointF[length]);
        }

        public void Add(double[] values)
        {
            samples[next] = values;
            next = (next + 1) % Limit;
            if (size < Limit)
                size++;
        }

        public void Clear()
        {
            Array.Clear(samples, 0, Limit);
            size = next = 0;
        }

        public int Plot(
            int metric,
            int left,
            int right,
            int bottom,
            int height,
            out PointF[] line,
            out PointF[] area
        )
        {
            // A missing reading breaks the curve. Do not join samples across gaps.
            int count = 0;
            while (count < size && samples[(next + Limit - count - 1) % Limit][metric] >= 0)
                count++;
            line = area = null;
            if (count < 2)
                return count;
            line = Buffer(count);
            area = Buffer(count + 2);
            for (int i = 0; i < count; i++)
            {
                double value = samples[(next + Limit - count + i) % Limit][metric];
                line[i] = area[i] = new PointF(
                    right - (count - 1 - i) * (right - left) / (Limit - 1f),
                    bottom - (float)value * height / 100f
                );
            }
            area[count] = new PointF(right, bottom);
            area[count + 1] = new PointF(line[0].X, bottom);
            return count;
        }
    }

    sealed class PerfIsland : Form
    {
        readonly Island host;
        static readonly string[] labels = { "CPU", "GPU", "RAM", "SSD" };
        static readonly string[] descriptions = { "Процессор", "Видеокарта", "Память", "Диск" };
        static readonly int[] intervals = { 500, 1000, 2000, 5000 };
        public static readonly Color[] inkColors =
        {
            Color.FromArgb(86, 220, 246),
            Color.FromArgb(134, 233, 165),
            Color.FromArgb(189, 161, 255),
            Color.FromArgb(255, 185, 104),
        };
        public readonly GameInfo side;
        static Color[] bases
        {
            get { return surfaces; }
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetStyle(IntPtr h, int index, int value);

        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        volatile bool stopping;
        volatile int period;
        volatile double[] latest;
        double[] displayed;
        readonly MeterHistory history = new MeterHistory();
        public int mask,
            theme,
            scale,
            opacity,
            rate,
            mode;
        public bool graphs,
            locked,
            above,
            enabled,
            drag;
        public Point anchor;
        Point offset,
            downPoint;
        public bool bubble;
        bool moved;
        public double[] Data
        {
            get { return displayed; }
        }

        // When the body passes input through to a game, keep just two small
        // controls interactive. The two zones are owned by this form.
        sealed class Handles : Form
        {
            readonly PerfIsland meter;

            public Handles(PerfIsland p)
            {
                meter = p;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                Opacity = 0.012;
                Cursor = Cursors.Hand;
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x08000080;
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21)
                {
                    m.Result = new IntPtr(3);
                    return;
                }
                base.WndProc(ref m);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (
                    e.Button != MouseButtons.Left
                    || !ClientRectangle.Contains(e.Location)
                    || Region == null
                    || !Region.IsVisible(e.Location)
                )
                    return;
                if (e.X < Width / 2)
                    meter.Fold();
                else
                {
                    meter.locked = false;
                    meter.Apply();
                }
            }

            public void Sync()
            {
                if (!meter.locked || meter.bubble || !meter.Visible)
                {
                    Hide();
                    return;
                }
                int width = meter.U(24),
                    height = meter.U(34);
                Bounds = meter.Bounds;
                var r = new Region(new Rectangle(0, (Height - height) / 2, width, height));
                r.Union(new Rectangle(Width - width, (Height - height) / 2, width, height));
                Region = r;
                TopMost = meter.above;
                if (!Visible)
                    Show(meter);
            }
        }

        Handles handles;
        bool pressed;

        public void Fold()
        {
            Point center = new Point(
                Left + (Width + (bubble && side.enabled ? Width + Gap : 0)) / 2,
                Top + Height / 2
            );
            bubble = !bubble;
            enabled = true;
            LayoutMeter(center);
        }

        public int Gap
        {
            get { return U(8); }
        }

        int cellWidth,
            cellHeight,
            edge,
            grip;
        bool started;

        int ReadOpt(string name, int def, int lo, int hi)
        {
            return host.Read("Stats" + name, def, lo, hi);
        }

        public PerfIsland(Island app)
        {
            host = app;
            bubble = ReadOpt("Bubble", 0, 0, 1) != 0;
            Text = "All in Windows • Нагрузка";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            enabled = ReadOpt("Visible", 1, 0, 1) != 0;
            above = ReadOpt("Top", 1, 0, 1) != 0;
            locked = ReadOpt("Lock", 0, 0, 1) != 0;
            mask = ReadOpt("Mask", 15, 1, 15);
            scale = ReadOpt("Scale", 100, minScale, maxScale);
            opacity = ReadOpt("Opacity", 91, 25, 100);
            rate = ReadOpt("Rate", 1, 0, 3);
            graphs = ReadOpt("Charts", 1, 0, 1) != 0;
            mode = ReadOpt("Layout", 0, 0, 2);
            theme = app.ReadTheme("StatsTheme", new[] { 0, 2, 5, 7 });
            var area = Screen.PrimaryScreen.WorkingArea;
            anchor = new Point(
                ReadOpt("X", area.Right - 410, -50000, 50000),
                ReadOpt("Y", area.Top + 56, -50000, 50000)
            );
            Cursor = Cursors.SizeAll;
            worker = new Thread(Sample);
            worker.IsBackground = true;
            worker.Name = "WinTool metrics";
            var menu = new ContextMenuStrip();

            menu.Items.Add(
                "Настроить мониторинг",
                null,
                delegate
                {
                    Edit();
                }
            );
            menu.Items.Add(
                "Закрепить и пропускать клики",
                null,
                delegate
                {
                    locked = true;
                    Apply();
                }
            );
            menu.Items.Add(
                "Вернуть на основной экран",
                null,
                delegate
                {
                    Recover();
                }
            );
            menu.Items.Add(
                "Скрыть островок",
                null,
                delegate
                {
                    enabled = false;
                    Apply();
                }
            );
            ContextMenuStrip = menu;
            side = new GameInfo(this, host);
            LocationChanged += delegate
            {
                if (started && Visible)
                    side.Sync();
            };
            Apply();
            worker.Start();
            started = true;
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
                p.ExStyle |= 0x08080080;
                if (locked && !bubble)
                    p.ExStyle |= 0x20;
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
            if (m.Msg == 0x84 && locked && !bubble)
            {
                m.Result = new IntPtr(-1);
                return;
            }
            base.WndProc(ref m);
            if (started && m.Msg == 0x7e && !stopping)
                BeginInvoke(
                    (Action)
                        delegate
                        {
                            if (!stopping)
                                Apply();
                        }
                );
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetMeterAlpha(Handle, opacity);
        }

        void Sample()
        {
            Meter meter = null;
            try
            {
                while (!stopping)
                {
                    int ms = period;
                    if (ms == 0)
                    {
                        if (meter != null)
                        {
                            meter.Dispose();
                            meter = null;
                        }
                        wake.WaitOne();
                        continue;
                    }
                    try
                    {
                        bool fresh = meter == null;
                        if (fresh)
                            meter = new Meter();
                        latest = meter.ReadAll();
                        if (fresh)
                            ms = Math.Min(ms, 500);
                    }
                    catch (Exception)
                    {
                        if (meter != null)
                            meter.Dispose();
                        meter = null;
                        latest = new double[] { -1, -1, -1, -1 };
                        ms = 2500;
                    }
                    wake.WaitOne(ms);
                }
            }
            finally
            {
                if (meter != null)
                    meter.Dispose();
                wake.Dispose();
            }
        }

        readonly System.Diagnostics.Stopwatch visibilityClock = System.Diagnostics.Stopwatch.StartNew();
        IntPtr lastFront;

        public void Recover()
        {
            enabled = true;
            bubble = false;
            above = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            anchor = new Point(area.Left + Math.Max(0, area.Width - 465), area.Top + 30);
            Apply();
            CheckWindow(true);
        }

        void Raise(Form form)
        {
            if (form == null || !form.Visible || !form.IsHandleCreated)
                return;
            if (IsIconic(form.Handle))
                ShowWindowAsync(form.Handle, 4);
            SetWindowPos(form.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x53);
        }

        void CheckWindow(bool force)
        {
            if (stopping || !enabled || drag || !started)
                return;
            IntPtr front = GetForegroundWindow();
            bool changed = front != lastFront;
            if (!force && !changed && visibilityClock.ElapsedMilliseconds < 650)
                return;
            lastFront = front;
            visibilityClock.Restart();
            bool lost = !Visible || !IsHandleCreated || !IsWindowVisible(Handle) || IsIconic(Handle);
            if (!Screen.FromRectangle(Bounds).WorkingArea.IntersectsWith(Bounds))
            {
                anchor = Screen.PrimaryScreen.WorkingArea.Location;
                anchor.Offset(28, 28);
                Location = anchor;
                lost = true;
            }
            if (lost)
            {
                if (!Visible)
                    Show();
                WindowState = FormWindowState.Normal;
                ShowWindowAsync(Handle, 4);
                Location = anchor;
                handles.Sync();
                side.Sync();
                Invalidate();
            }
            if (side.enabled && (!side.Visible || !IsWindowVisible(side.Handle) || IsIconic(side.Handle)))
            {
                side.Sync();
                ShowWindowAsync(side.Handle, 4);
                lost = true;
            }
            if (!above)
                return;
            bool covered =
                front != zero
                && front != Handle
                && (GetWindowLong(front, -20) & 8) != 0
                && (
                    Rect(front).IntersectsWith(Bounds)
                    || (side.Visible && Rect(front).IntersectsWith(side.Bounds))
                )
                && !IsDesktopSurface(front);
            if (force || changed || lost || covered || (GetWindowLong(Handle, -20) & 8) == 0)
            {
                Raise(this);
                Raise(side);
                Raise(handles);
            }
        }

        public void UpdateFrame()
        {
            if (!enabled)
                return;
            CheckWindow(false);
            var data = latest;
            if (data == null || data == displayed)
                return;
            displayed = data;
            history.Add(data);
            Invalidate();
        }

        void SavePosition(RegistryKey k)
        {
            k.SetValue("StatsX", anchor.X);
            k.SetValue("StatsY", anchor.Y);
        }

        void Persist()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(prefs))
            {
                k.SetValue("StatsSide", side.enabled ? 1 : 0);
                k.SetValue("StatsTarget", side.target);
                SavePosition(k);
                k.SetValue("StatsBubble", bubble ? 1 : 0);
                k.SetValue("StatsVisible", enabled ? 1 : 0);
                k.SetValue("StatsTop", above ? 1 : 0);
                k.SetValue("StatsLock", locked ? 1 : 0);
                k.SetValue("StatsMask", mask);
                k.SetValue("StatsCharts", graphs ? 1 : 0);
                k.SetValue("StatsScale", scale);
                k.SetValue("StatsOpacity", opacity);
                k.SetValue("StatsLayout", mode);
                k.SetValue("StatsThemePalette", theme);
                k.SetValue("StatsRate", rate);
            }
        }

        int U(int n)
        {
            return (int)Math.Round(n * scale / 100.0);
        }

        int Count
        {
            get
            {
                int n = 0;
                for (int i = 0; i < 4; i++)
                    if ((mask & (1 << i)) != 0)
                        n++;
                return n;
            }
        }
        int Columns
        {
            get
            {
                return mode == 0 ? Count
                    : mode == 1 ? 1
                    : Math.Min(2, Count);
            }
        }

        void ClampTo(Screen screen)
        {
            var area = screen.WorkingArea;
            anchor = new Point(
                Math.Max(
                    area.Left,
                    Math.Min(anchor.X, area.Right - Width - (bubble && side.enabled ? Width + Gap : 0))
                ),
                Math.Max(area.Top, Math.Min(anchor.Y, area.Bottom - Height))
            );
        }

        public void Apply()
        {
            LayoutMeter(null);
        }

        void LayoutMeter(Point? center)
        {
            int next = enabled ? intervals[rate] : 0;
            if (period != next)
            {
                period = next;
                if (started)
                    wake.Set();
            }
            int n = Count,
                cols = Columns,
                rows = (n + cols - 1) / cols;
            edge = U(7);
            grip = U(14);
            cellWidth = U(94);
            cellHeight = U(graphs ? 61 : 42);
            Size = bubble
                ? new Size(U(48), U(48))
                : new Size(edge * 2 + grip + cellWidth * cols + U(18), edge * 2 + cellHeight * rows);
            Cursor = bubble ? Cursors.Hand : Cursors.SizeAll;
            if (center.HasValue)
                anchor = new Point(
                    center.Value.X - (Width + (bubble && side.enabled ? Width + Gap : 0)) / 2,
                    center.Value.Y - Height / 2
                );
            ClampTo(Screen.FromPoint(center ?? anchor));
            Location = anchor;
            ShapeIsland(this, bubble ? Height : U(36));
            BackColor = bases[theme];
            TopMost = above;
            if (enabled && !Visible)
                Show();
            if (!enabled && Visible)
            {
                Hide();
                history.Clear();
                displayed = null;
            }
            if (IsHandleCreated)
            {
                int ex = GetWindowLong(Handle, -20),
                    style = locked && !bubble ? ex | 0x80020 : (ex | 0x80000) & ~0x20;
                if (ex != style)
                    SetStyle(Handle, -20, style);
                SetMeterAlpha(Handle, opacity);
            }
            if (handles == null)
                handles = new Handles(this);
            handles.Sync();
            side.Sync();
            Persist();
            Invalidate();
            CheckWindow(true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if ((locked && !bubble) || e.Button != MouseButtons.Left)
                return;
            if (!bubble && e.Clicks == 2 && e.X > U(24) && e.X < Width - U(25))
            {
                Edit();
                return;
            }
            pressed = true;
            downPoint = Control.MousePosition;
            moved = false;
            offset = e.Location;
            drag = true;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = (bubble || e.X < U(24) || e.X >= Width - U(25)) ? Cursors.Hand : Cursors.SizeAll;
            if (!drag)
                return;
            if (
                !moved
                && Math.Abs(Control.MousePosition.X - downPoint.X)
                    + Math.Abs(Control.MousePosition.Y - downPoint.Y)
                    < 4
            )
                return;
            moved = true;
            var p = Control.MousePosition;
            Location = new Point(p.X - offset.X, p.Y - offset.Y);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!drag || Capture)
                return;
            drag = false;
            anchor = Location;
            ClampTo(Screen.FromControl(this));
            Location = anchor;
            Persist();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool click =
                pressed && !moved && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
            pressed = false;
            base.OnMouseUp(e);
            if (drag)
                Capture = false;
            if (!click)
                return;
            if (bubble || (offset.X < U(24) && e.X < U(24)))
                Fold();
            else if (offset.X >= Width - U(25) && e.X >= Width - U(25))
            {
                locked = true;
                Apply();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = Width,
                h = Height;
            MeterSurface(g, ClientRectangle, bases[theme]);
            if (bubble)
            {
                var ring = new Rectangle(U(4), U(4), w - 2 * U(4) - 1, h - 2 * U(4) - 1);
                for (int i = 0; i < 4; i++)
                {
                    using (var basePen = new Pen(Color.FromArgb(48, 255, 255, 255), U(3)))
                        g.DrawArc(basePen, ring, -87 + 90 * i, 83);
                    float value =
                        (displayed == null || displayed[i] < 0 || (mask & (1 << i)) == 0)
                            ? 0
                            : (float)displayed[i];
                    using (var stroke = new Pen(inkColors[i], U(3)))
                        g.DrawArc(stroke, ring, -87 + 90 * i, Math.Max(1f, 83 * value / 100));
                }
                using (var p = new Pen(Color.White, U(2)))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(
                        p,
                        new[]
                        {
                            new Point(U(13), U(25)),
                            new Point(U(19), U(25)),
                            new Point(U(22), U(17)),
                            new Point(U(26), U(31)),
                            new Point(U(29), U(24)),
                            new Point(U(35), U(24)),
                        }
                    );
                }
                return;
            }
            MeterChevron(g, U(10), h / 2, U(5), U(2), false);
            Outline(g, this, U(36), Color.FromArgb(55, 255, 255, 255));
            Txt(
                g,
                locked ? "\uE72E" : "\uE785",
                new Rectangle(w - U(25), 0, U(25), h),
                U(14),
                locked ? accents[0] : Color.White,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            using (var name = new Font("Segoe UI", U(11), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var number = new Font("Segoe UI", U(18), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var line = new Pen(Color.FromArgb(38, 255, 255, 255)))
            {
                int j = 0;
                for (int i = 0; i < 4; i++)
                {
                    if ((mask & (1 << i)) == 0)
                        continue;
                    int col = j % Columns,
                        row = j / Columns;
                    j++;
                    int x = edge + grip + col * cellWidth,
                        y = edge + row * cellHeight;
                    if (col > 0)
                        g.DrawLine(line, x, y + U(6), x, y + cellHeight - U(6));
                    if (row > 0)
                        g.DrawLine(line, x + U(9), y, x + cellWidth - U(9), y);
                    Color accent = inkColors[i];
                    using (var ink = new SolidBrush(accent))
                    {
                        g.FillEllipse(ink, x + U(12), y + U(7), U(6), U(6));
                        g.DrawString(labels[i], name, ink, x + U(20), y + U(2));
                    }
                    double value = displayed == null ? -1 : displayed[i];
                    string s = value < 0 ? "—" : Math.Round(value) + "%";
                    g.DrawString(s, number, Brushes.White, x + U(9), y + U(16));
                    if (!graphs)
                        continue;
                    int x0 = x + U(12),
                        x1 = x + cellWidth - U(12),
                        bottom = y + cellHeight - U(5);
                    g.DrawLine(line, x0, bottom, x1, bottom);
                    if (value < 0)
                        continue;
                    PointF[] points,
                        area;
                    int count = history.Plot(i, x0, x1, bottom, U(14), out points, out area);
                    if (count > 1)
                    {
                        using (var pen = new Pen(accent, Math.Max(1.35f, U(2) * .82f)))
                        {
                            pen.LineJoin = LineJoin.Round;
                            g.DrawLines(pen, points);
                        }
                        using (var wash = new SolidBrush(Color.FromArgb(38, accent)))
                            g.FillPolygon(wash, area);
                    }
                    if (count > 0)
                        using (var ink = new SolidBrush(accent))
                            g.FillEllipse(
                                ink,
                                x1 - U(2),
                                bottom - (float)value * U(14) / 100f - U(2),
                                U(4),
                                U(4)
                            );
                }
            }
        }

        public void AddMenu(ContextMenuStrip menu)
        {
            var show = new ToolStripMenuItem("Показывать нагрузку");
            var pin = new ToolStripMenuItem("Закрепить и пропускать клики");
            var frames = new ToolStripMenuItem();
            frames.Click += delegate
            {
                side.ToggleFrames();
            };
            menu.Items.Add(frames);
            menu.Opening += delegate
            {
                frames.Text = side.Running ? "Остановить FPS" : "Запустить FPS";
                show.Checked = enabled;
                pin.Checked = locked;
                pin.Enabled = enabled;
            };
            show.Click += delegate
            {
                enabled = !enabled;
                Apply();
            };
            pin.Click += delegate
            {
                locked = !locked;
                Apply();
            };
            menu.Items.Add(
                "Настроить мониторинг",
                null,
                delegate
                {
                    Edit();
                }
            );
            menu.Items.Add(show);
            menu.Items.Add(pin);
            menu.Items.Add(
                "Вернуть мониторинг",
                null,
                delegate
                {
                    Recover();
                }
            );
            menu.Items.Add(new ToolStripSeparator());
        }

        public void Edit()
        {
            host.Go(1);
        }

        public void Shutdown()
        {
            side.Dispose();
            if (handles != null)
                handles.Dispose();
            stopping = true;
            try
            {
                wake.Set();
            }
            catch (ObjectDisposedException) { }
            Hide();
            Dispose();
        }
    }
}
