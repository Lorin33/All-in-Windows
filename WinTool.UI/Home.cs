using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using WinTool.Core;
using WinTool.UI;

partial class Island
{
    static Color C(int rgb)
    {
        return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
    }

    static readonly Color[] accents =
    {
        C(0x64e2c5),
        C(0x91acff),
        C(0xe4acff),
        C(0xffbf7c),
        C(0xff93ad),
        C(0xc5e986),
    };

    static void Fill(Graphics g, Rectangle r, int radius, Color c)
    {
        if (r.Width < 1 || r.Height < 1)
            return;
        using (var path = Round(r, Math.Max(1, Math.Min(2 * radius, Math.Min(r.Width, r.Height)))))
        using (var b = new SolidBrush(c))
            g.FillPath(b, path);
    }

    static void Txt(
        Graphics g,
        string s,
        Rectangle r,
        int px,
        Color c,
        bool bold = false,
        int align = 0,
        string face = "Segoe UI"
    )
    {
        using (var f = new Font(face, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(c))
        using (
            var fmt = new StringFormat
            {
                Alignment = (StringAlignment)align,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            }
        )
            g.DrawString(s, f, b, r, fmt);
    }

    static void FolderMark(Graphics g, int x, int y, int w, Color ink, Color? inside = null)
    {
        int h = w * 7 / 10;
        using (var path = new GraphicsPath())
        {
            path.AddLines(
                new Point[]
                {
                    new Point(x, y + h),
                    new Point(x, y),
                    new Point(x + w * 4 / 10, y),
                    new Point(x + w * 55 / 100, y + h / 4),
                    new Point(x + w, y + h / 4),
                    new Point(x + w, y + h),
                }
            );
            path.CloseFigure();
            using (var b = new SolidBrush(inside ?? Color.FromArgb(52, ink)))
                g.FillPath(b, path);
            using (var p = new Pen(ink, Math.Max(1.6f, w * .075f)))
            {
                p.LineJoin = LineJoin.Round;
                g.DrawPath(p, path);
            }
        }
    }

    sealed partial class Home : Form
    {
        readonly Island app;
        readonly PerfIsland stats;
        readonly Color bg = C(0x12151c),
            side = C(0x191d27),
            card = C(0x1e2330),
            muted = C(0xa6b1c6),
            white = C(0xf3f6fc),
            mint = accents[0];
        readonly string[] tabs =
        {
            "Панель задач",
            "Мониторинг",
            "VPN",
            "Zapret",
            "Папки",
            "Плеер",
            "Утилиты",
            "Приложение",
            "Об авторе",
        };
        readonly string[] glyph =
        {
            "\uE7F4",
            "\uE9D9",
            "\uE774",
            "\uE72E",
            "\uE8B7",
            "\uE8D6",
            "\uE90F",
            "\uE713",
            "\uE946",
        };
        readonly List<KeyValuePair<Rectangle, Action>> hits = new List<KeyValuePair<Rectangle, Action>>();
        readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 700 };
        int tab,
            dy;
        double nav,
            from;
        Point pointer = new Point(-1, -1),
            grip;
        bool dragging,
            auto;
        Action<int> slide;

        public Home(Island host, int initial)
        {
            app = host;
            stats = app.monitor;
            tab = initial;
            nav = initial;
            Text = WindowsTitle;
            Icon = Logo();
            InitMode();
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = bg;
            ClientSize = new Size(826, 622);
            KeyPreview = true;
            MinimumSize = new Size(660, 500);
            ResizeRedraw = true;
            Resize += delegate
            {
                FitWindow();
            };
            FitWindow();
            var ar = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(ar.X + (ar.Width - Width) / 2, ar.Y + (ar.Height - Height) / 2);
            catalog = LoadCache(app.happ);
            if (catalog != null)
            {
                provider = catalog.activeGroup;
                server = catalog.activeServer;
            }
            reduced = app.Read("ReduceMotion", 0, 0, 1) != 0;
            quiet = app.Read("Economy", 0, 0, 1) != 0;
            closeToTray = app.Read("HideToTray", 1, 0, 1) != 0;
            refresh.Interval = quiet ? 1800 : 800;
            frames.Interval = quiet ? 65 : 33;
            SeeTab();
            VisibleChanged += delegate
            {
                if (!app.music.IsDisposed)
                    app.music.Observe(tab == 5 && Visible);
            };
            InitMotion();
            Shown += delegate
            {
                LoadPage();
                if (ClientId(app.happ) == 0 && catalog == null && app.happReady && HappView.Available())
                    Scan(null, false, true);
            };
            using (var k = Registry.CurrentUser.OpenSubKey(runKey))
                auto = k != null && k.GetValue(NameApp) != null;
            motion.Tick += delegate
            {
                double t = Math.Min(1, watch.Elapsed.TotalMilliseconds / 180.0);
                double ease = 1 - Math.Pow(1 - t, 3);
                nav = from + (tab - from) * (t * t * (3 - 2 * t));
                fade = t * t * (3 - 2 * t);
                dy = (int)Math.Round((1 - ease) * direction * 13);
                if (t >= 1)
                {
                    motion.Stop();
                    if (previous != null)
                    {
                        previous.Dispose();
                        previous = null;
                    }
                }
                Invalidate();
            };
            refresh.Tick += delegate
            {
                if (
                    Visible
                    && WindowState != FormWindowState.Minimized
                    && !motion.Enabled
                    && (tab == 1 || tab == 2 || tab == 3 || tab == 5 || (tab == 8 && copyTime.IsRunning))
                )
                    Invalidate();
            };
            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    if (inGame)
                        ToggleMode();
                    else if (!modeTimer.Enabled)
                        Close();
                }
                if (e.Control && e.KeyCode == Keys.Tab && !inGame && !modeTimer.Enabled)
                    SelectTab((tab + 1) % tabs.Length);
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (catalog != null)
                    catalog.Dispose();
                motion.Dispose();
                refresh.Dispose();
                frames.Dispose();
                DisposeMode();
                foreach (var frame in banner)
                    if (frame != null)
                        frame.Dispose();
                if (previous != null)
                    previous.Dispose();
            }
            base.Dispose(disposing);
        }

        public void SelectTab(int index)
        {
            if (inGame || modeTimer.Enabled)
                FinishMode(false);
            if (index != tab)
                gamePage = false;
            if (index == tab)
            {
                if (index == 1)
                    gamePage = false;
                SeeTab();
                Invalidate();
                return;
            }
            popup = null;
            if (previous != null)
            {
                previous.Dispose();
                previous = null;
            }
            fade = 1;
            dy = 0;
            direction = index > tab ? 1 : -1;
            if (reduced)
            {
                motion.Stop();
                tab = index;
                nav = index;
                SeeTab();
                LoadPage();
                Invalidate();
                return;
            }
            var frame = new Bitmap(vw, vh);
            using (var g = Graphics.FromImage(frame))
            using (var pe = new PaintEventArgs(g, new Rectangle(0, 0, vw, vh)))
            {
                g.TranslateTransform(-(extraX / 2), -(extraY / 2));
                PaintWindows(pe);
            }
            previous = frame;
            fade = 0;
            from = nav;
            tab = index;
            SeeTab();
            dy = 13 * direction;
            watch.Restart();
            motion.Start();
            LoadPage();
            Invalidate();
        }

        void Hit(Rectangle r, Action act)
        {
            if (r.X > 204 && r.Y > 73)
                r.Y += dy;
            hits.Add(new KeyValuePair<Rectangle, Action>(r, act));
        }

        Action Find(Point p)
        {
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Key.Contains(p))
                    return hits[i].Value;
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            pointer = Logical(e.Location);
            int edge = Edge(e.Location);
            if (edge != 0)
            {
                Capture = false;
                SendMessageW(Handle, 0x112, new IntPtr(0xf000 + edge), IntPtr.Zero);
                return;
            }
            if (popup != null)
            {
                Choose(HoverOption(pointer));
                return;
            }
            if (brand.Contains(pointer))
            {
                ToggleMode();
                return;
            }
            if (modeTimer.Enabled)
                return;
            if (!inGame && tab == 3 && app.testingFlow && pointer.X >= 210 && pointer.Y >= 80)
                return;
            if (
                !inGame
                && maxScroll > 0
                && pointer.X >= 191
                && pointer.X < 204
                && pointer.Y >= 127
                && pointer.Y < 127 + navHeight
            )
            {
                scrollDrag = true;
                scrollOffset = Thumb.Contains(pointer) ? pointer.Y - Thumb.Y : Thumb.Height / 2;
                Capture = true;
                ScrollNav(pointer.Y);
                return;
            }
            var action = Find(pointer);
            if (action != null)
            {
                action();
                if (!IsDisposed)
                    Invalidate();
                return;
            }
            if (pointer.Y < 82 && e.Clicks == 2)
            {
                Expand(false);
                return;
            }
            if (pointer.Y < 82 && !full)
            {
                dragging = true;
                grip = e.Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var old = pointer;
            pointer = Logical(e.Location);
            if (popup != null)
            {
                int row = HoverOption(pointer);
                if (row == popup.focus)
                    return;
                popup.focus = row;
                Cursor = popup.focus >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
                return;
            }
            if (scrollDrag)
            {
                ScrollNav(pointer.Y);
                return;
            }
            if (dragging)
            {
                var p = Control.MousePosition;
                Location = new Point(p.X - grip.X, p.Y - grip.Y);
                return;
            }
            if (slide != null)
            {
                slide(pointer.X);
                Invalidate();
                return;
            }
            int edge = Edge(e.Location);
            if (edge != 0)
            {
                Cursor =
                    edge <= 2 ? Cursors.SizeWE
                    : edge == 3 || edge == 6 ? Cursors.SizeNS
                    : edge == 4 || edge == 8 ? Cursors.SizeNWSE
                    : Cursors.SizeNESW;
                return;
            }
            if (Cursor != Cursors.Default && Cursor != Cursors.Hand)
                Cursor = Cursors.Default;
            var hit = Find(pointer);
            if (hit == Find(old))
                return;
            Cursor = hit != null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                scrollDrag = dragging = false;
                slide = null;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            scrollDrag = dragging = false;
            slide = null;
            Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            pointer = new Point(-1, -1);
            Invalidate();
            base.OnMouseLeave(e);
        }

        void Button(Graphics g, int x, int y, int w, string s, Action a, bool strong = false, int h = 38)
        {
            var r = new Rectangle(x, y, w, h);
            Fill(
                g,
                r,
                11,
                strong ? (r.Contains(pointer) ? C(0x9af5d9) : mint)
                    : r.Contains(pointer) ? C(0x404c60)
                    : C(0x2d3545)
            );
            Txt(g, s, r, 14, strong ? bg : white, true, 1);
            Hit(r, a);
        }

        void Toggle(Graphics g, int x, int y, int w, string label, bool state, Action act)
        {
            var r = new Rectangle(x, y, w, 42);
            if (r.Contains(pointer))
                Fill(g, r, 10, C(0x272e3d));
            Txt(g, label, new Rectangle(x + 9, y, w - 65, 42), 15, white);
            double target = state ? 1 : 0,
                value;
            if (!switches.TryGetValue(label, out value))
                value = target;
            if (!reduced && Math.Abs(value - target) > .012)
            {
                value += (target - value) * switchStep;
                switching = true;
            }
            else
                value = target;
            switches[label] = value;
            Color track = Color.FromArgb(
                (int)(76 + 24 * value),
                (int)(86 + 140 * value),
                (int)(106 + 91 * value)
            );
            Fill(g, new Rectangle(r.Right - 51, y + 10, 42, 22), 11, track);
            Fill(
                g,
                new Rectangle(r.Right - 48 + (int)Math.Round(20 * value), y + 13, 16, 16),
                8,
                value > .5 ? bg : white
            );
            Hit(r, act);
        }

        void SliderRow(
            Graphics g,
            int y,
            string text,
            int val,
            int min,
            int max,
            string suffix,
            Action<int> change
        )
        {
            Txt(g, text, new Rectangle(258, y, 300, 30), 15, white);
            Txt(g, val + suffix, new Rectangle(570, y, 194, 30), 14, mint, true, 2);
            int x = 262,
                w = 495,
                dx = (val - min) * w / (max - min);
            Fill(g, new Rectangle(x, y + 40, w, 5), 3, C(0x41495a));
            Fill(g, new Rectangle(x, y + 40, dx, 5), 3, mint);
            Fill(g, new Rectangle(x + dx - 7, y + 35, 15, 15), 8, mint);
            Hit(
                new Rectangle(x - 9, y + 29, w + 18, 26),
                delegate
                {
                    int last = val;
                    slide = delegate(int mouse)
                    {
                        int next =
                            min
                            + (int)
                                Math.Round(Math.Min(1, Math.Max(0, (mouse - x) / (double)w)) * (max - min));
                        if (next != last)
                        {
                            last = next;
                            change(next);
                        }
                    };
                    Capture = true;
                    slide(pointer.X);
                }
            );
        }

        sealed class Choice
        {
            public Rectangle box,
                field;
            public string[] labels;
            public int index,
                focus,
                first,
                slots,
                step;
            public Action<int> set;
            public Action<Graphics, int, Rectangle> draw;
            public readonly System.Diagnostics.Stopwatch age = System.Diagnostics.Stopwatch.StartNew();
        }

        Choice popup;
        readonly Bitmap[] banner = new Bitmap[240];
        readonly byte[][] compressed = new byte[240][];
        readonly System.Diagnostics.Stopwatch loop = System.Diagnostics.Stopwatch.StartNew();
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 30 };
        Bitmap previous;
        double fade = 1;
        int direction;
        readonly Dictionary<string, double> switches = new Dictionary<string, double>();
        bool switching;
        double switchStep;
        long lastSwitchFrame;
        int paintedFrame = -1;
        int BannerIndex
        {
            get { return (int)((loop.ElapsedMilliseconds % 9200) * banner.Length / 9200); }
        }

        void SyncTimers()
        {
            bool showing =
                Visible && WindowState != FormWindowState.Minimized && !inGame && !modeTimer.Enabled;
            demoPulse.Enabled =
                Visible
                && WindowState != FormWindowState.Minimized
                && inGame
                && !modeTimer.Enabled
                && gamesSelected
                && openCard >= 0
                && cards[openCard].Clock.IsRunning;
            refresh.Enabled = showing;
            frames.Enabled = showing && (navExtra != extraY || !HideAd || switching || popup != null);
        }

        void InitMotion()
        {
            VisibleChanged += delegate
            {
                SyncTimers();
            };
            Resize += delegate
            {
                SyncTimers();
            };
            if (!HideAd)
                LoadBanner();
            frames.Tick += delegate
            {
                if (!Visible || WindowState == FormWindowState.Minimized)
                    return;
                if (navExtra != extraY)
                {
                    int diff = extraY - navExtra;
                    navExtra += reduced || Math.Abs(diff) < 3 ? diff : (int)Math.Round(diff * .36);
                    SeeTab();
                    Invalidate();
                }
                bool animating =
                    navExtra != extraY || switching || (popup != null && popup.age.ElapsedMilliseconds < 200);
                frames.Interval =
                    quiet ? 65
                    : animating ? 15
                    : 33;
                if (animating)
                    Invalidate();
                else if (HideAd)
                    frames.Stop();
                else if (paintedFrame != BannerIndex)
                    Invalidate(BannerPixels());
            };
            Deactivate += delegate
            {
                popup = null;
                Invalidate();
            };
        }

        void LoadBanner()
        {
            using (var src = typeof(Home).Assembly.GetManifestResourceStream("WinTool.Banner"))
            using (var reader = new BinaryReader(src))
            {
                for (int i = 0; i < compressed.Length; i++)
                    compressed[i] = reader.ReadBytes(reader.ReadInt32());
            }
        }

        Rectangle BannerPixels()
        {
            float z = Zoom;
            return Rectangle.FromLTRB(
                (int)Math.Floor(14 * z),
                (int)Math.Floor((427 + navExtra) * z),
                (int)Math.Ceiling(190 * z),
                (int)Math.Ceiling((526 + navExtra) * z)
            );
        }

        void PaintBanner(Graphics g)
        {
            if (HideAd)
                return;
            if (compressed[0] == null && banner[0] == null)
                LoadBanner();
            int index = paintedFrame = BannerIndex;
            if (banner[index] == null)
            {
                using (var data = new MemoryStream(compressed[index]))
                using (var im = Image.FromStream(data))
                {
                    var img = new Bitmap(176, 99, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    using (var canvas = Graphics.FromImage(img))
                    {
                        canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        canvas.DrawImage(im, new Rectangle(0, 0, 176, 99));
                    }
                    banner[index] = img;
                    compressed[index] = null;
                }
            }
            var state = g.Save();
            var box = new Rectangle(14, 427 + navExtra, 176, 99);
            g.SetClip(box, CombineMode.Intersect);
            using (var brush = new SolidBrush(side))
                g.FillRectangle(brush, box);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var attr = new System.Drawing.Imaging.ImageAttributes())
            {
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(banner[index], box, 0, 0, 176, 99, GraphicsUnit.Pixel, attr);
            }
            g.Restore(state);
        }

        void Choose(int n)
        {
            var p = popup;
            popup = null;
            if (p != null && n >= 0 && n < p.labels.Length)
                p.set(n);
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (popup == null && !modeTimer.Enabled)
            {
                if (key == Keys.Escape && !inGame && tab == 1 && gamePage)
                {
                    gamePage = false;
                    Invalidate();
                    return true;
                }
                if (key == Keys.Escape && inGame && openCard >= 0)
                {
                    openCard = -1;
                    SyncTimers();
                    Invalidate();
                    return true;
                }
                if (!inGame && key == (Keys.Control | Keys.Shift | Keys.Tab))
                {
                    SelectTab((tab + tabs.Length - 1) % tabs.Length);
                    return true;
                }
                if (!inGame && key == (Keys.Control | Keys.Tab))
                {
                    SelectTab((tab + 1) % tabs.Length);
                    return true;
                }
                if (
                    !inGame
                    && ((int)key >= (int)(Keys.Alt | Keys.D1) && (int)key <= (int)(Keys.Alt | Keys.D9))
                )
                {
                    SelectTab((int)key - (int)(Keys.Alt | Keys.D1));
                    return true;
                }
                if (inGame && key == (Keys.Control | Keys.G))
                {
                    app.OpenGoonTracker();
                    return true;
                }
            }
            if (key == Keys.F11)
            {
                Expand(true);
                return true;
            }
            if (key == Keys.Escape && full)
            {
                Expand(false);
                return true;
            }
            if (key == (Keys.Control | Keys.Space))
            {
                ToggleMode();
                return true;
            }
            if (popup == null)
                return base.ProcessCmdKey(ref msg, key);
            if (key == Keys.Down || key == Keys.Up)
                popup.focus =
                    (popup.focus + popup.labels.Length + (key == Keys.Up ? -1 : 1)) % popup.labels.Length;
            else if (key == Keys.PageDown || key == Keys.PageUp)
                popup.focus = Math.Max(
                    0,
                    Math.Min(
                        popup.labels.Length - 1,
                        popup.focus + (key == Keys.PageDown ? popup.slots : -popup.slots)
                    )
                );
            else if (key == Keys.Enter || key == Keys.Space)
                Choose(popup.focus);
            else if (key == Keys.Escape)
                Choose(-1);
            else
                return base.ProcessCmdKey(ref msg, key);
            if (popup != null)
                popup.first = Math.Max(
                    0,
                    Math.Min(popup.focus, Math.Max(popup.first, popup.focus - popup.slots + 1))
                );
            Invalidate();
            return true;
        }

        void ScrollNav(int y)
        {
            scroll = Math.Max(
                0,
                Math.Min(
                    maxScroll,
                    (y - 127 - scrollOffset) * maxScroll / Math.Max(1, navHeight - Thumb.Height)
                )
            );
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (inGame || modeTimer.Enabled)
                return;
            if (Logical(e.Location).X < 205 && popup == null)
            {
                scroll = Math.Max(0, Math.Min(maxScroll, scroll - Math.Sign(e.Delta) * 60));
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
            if (popup == null)
                return;
            popup.first = Math.Min(
                popup.labels.Length - popup.slots,
                Math.Max(0, popup.first + (e.Delta < 0 ? 3 : -3))
            );
            popup.focus = HoverOption(Logical(e.Location));
            Invalidate();
        }

        int HoverOption(Point p)
        {
            if (popup == null || !popup.box.Contains(p) || p.Y < popup.box.Y + 6)
                return -1;
            int n = (p.Y - popup.box.Y - 6) / popup.step;
            return n < popup.slots ? popup.first + n : -1;
        }

        void PaintOptions(Graphics g)
        {
            if (popup == null)
                return;
            var p = popup;
            var r = p.box;
            var save = g.Save();
            double u = Math.Min(1, p.age.Elapsed.TotalMilliseconds / 155);
            int shift = (int)(9 * Math.Pow(1 - u, 3));
            g.TranslateTransform(0, -shift);
            Fill(g, Rectangle.Inflate(r, 4, 4), 16, Color.FromArgb(86, 0, 0, 0));
            Fill(g, Rectangle.Inflate(r, 1, 1), 13, C(0x485867));
            Fill(g, r, 12, C(0x202936));
            if (p.slots < p.labels.Length)
            {
                int h = Math.Max(14, (r.Height - 16) * p.slots / p.labels.Length);
                Fill(
                    g,
                    new Rectangle(
                        r.Right - 6,
                        r.Y + 8 + (r.Height - 16 - h) * p.first / (p.labels.Length - p.slots),
                        3,
                        h
                    ),
                    2,
                    mint
                );
            }
            for (int i = p.first; i < p.first + p.slots; i++)
            {
                var row = new Rectangle(r.X + 6, r.Y + 6 + (i - p.first) * p.step, r.Width - 14, p.step - 1);
                if (p.focus == i || p.index == i)
                    Fill(g, row, 8, p.index == i ? C(0x284742) : C(0x354151));
                if (p.draw != null)
                    p.draw(g, i, new Rectangle(row.X + 7, row.Y, row.Width - 36, row.Height));
                else
                    Txt(
                        g,
                        p.labels[i],
                        new Rectangle(row.X + 7, row.Y, row.Width - 34, 36),
                        14,
                        p.index == i ? mint : white
                    );
                if (p.index == i)
                    Txt(
                        g,
                        "\uE73E",
                        new Rectangle(row.Right - 27, row.Y, 24, 36),
                        13,
                        mint,
                        false,
                        1,
                        "Segoe MDL2 Assets"
                    );
            }
            g.Restore(save);
        }

        void SelectBox(
            Graphics g,
            int x,
            int y,
            int w,
            string title,
            string[] options,
            int idx,
            Action<int> changed,
            Action<Graphics, int, Rectangle> draw = null,
            int step = 37
        )
        {
            Txt(g, title, new Rectangle(x, y, w, 25), 13, muted);
            var r = new Rectangle(x, y + 28, w, step > 40 ? 52 : 40);
            bool active = popup != null && popup.field == r;
            if (active)
                Fill(g, Rectangle.Inflate(r, 1, 1), 11, mint);
            Fill(g, r, 10, r.Contains(pointer) || active ? C(0x354251) : C(0x2b3343));
            if (draw != null)
                draw(g, idx, new Rectangle(x + 10, r.Y, w - 45, r.Height));
            else
                Txt(g, options[idx], new Rectangle(x + 10, y + 28, w - 38, 40), 14, white);
            Txt(
                g,
                active ? "\uE70E" : "\uE70D",
                new Rectangle(r.Right - 30, r.Y, 22, r.Height),
                11,
                mint,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            Hit(
                r,
                delegate
                {
                    int room = Math.Max(vh - r.Bottom - 24, r.Top - 97);
                    int slots = Math.Min(options.Length, Math.Max(1, Math.Min(8, room / step)));
                    int h = slots * step + 12,
                        py = r.Bottom + h + 12 > vh ? r.Top - h - 6 : r.Bottom + 6;
                    popup = new Choice
                    {
                        field = r,
                        box = new Rectangle(x, py, w, h),
                        index = idx,
                        focus = idx,
                        labels = options,
                        set = changed,
                        draw = draw,
                        step = step,
                        slots = slots,
                        first = Math.Min(options.Length - slots, Math.Max(0, idx - slots / 2)),
                    };
                }
            );
        }

        void Palette(
            Graphics g,
            int x,
            int y,
            int w,
            int index,
            Action<int> change,
            bool accent = false,
            string caption = null
        )
        {
            var labels = accent ? accentNames : schemeNames;
            var paints = accent ? accents : surfaces;
            SelectBox(
                g,
                x,
                y,
                w,
                caption ?? (accent ? "Акцент" : "Фон"),
                labels,
                index,
                change,
                delegate(Graphics gr, int i, Rectangle r)
                {
                    int cy = r.Y + r.Height / 2;
                    Fill(gr, new Rectangle(r.X, cy - 8, 16, 16), 8, paints[i]);
                    using (var p = new Pen(Color.FromArgb(95, 255, 255, 255)))
                        gr.DrawEllipse(p, r.X, cy - 8, 16, 16);
                    Txt(gr, labels[i], new Rectangle(r.X + 21, r.Y, r.Width - 17, r.Height), 13, white);
                }
            );
        }

        void ScaleRow(Graphics g, int y, string caption, int scale, Action<int> change)
        {
            SliderRow(
                g,
                y,
                caption,
                scale,
                minScale,
                maxScale,
                " %",
                delegate(int n)
                {
                    change(Math.Abs(n - 100) <= 1 ? 100 : n);
                }
            );
        }

        void ScreenBox(Graphics g, int x, int y, int w, Point pos, Action<Screen> select)
        {
            var screens = Screen.AllScreens;
            Array.Sort(
                screens,
                delegate(Screen a, Screen b)
                {
                    return a.Bounds.Left.CompareTo(b.Bounds.Left);
                }
            );
            var labels = new string[screens.Length];
            int idx = 0;
            for (int i = 0; i < screens.Length; i++)
            {
                labels[i] =
                    screens.Length == 3 ? new[] { "Левый", "Центральный", "Правый" }[i] : "Экран " + (i + 1);
                if (screens[i].Bounds.Contains(pos))
                    idx = i;
            }
            SelectBox(
                g,
                x,
                y,
                w,
                "Монитор",
                labels,
                idx,
                delegate(int i)
                {
                    select(screens[i]);
                }
            );
        }

        void Section(Graphics g, int y, int h)
        {
            Fill(g, new Rectangle(234, y, 558, h), 18, card);
        }

        void WindowButtons(Graphics g)
        {
            for (int i = -1; i < 2; i++)
            {
                int j = i;
                var r = new Rectangle(734 + i * 40 + extraX, 20, 36, 36);
                if (r.Contains(pointer))
                    Fill(g, r, 10, i == 1 ? C(0x99394c) : C(0x343d4a));
                Txt(
                    g,
                    i == 1 ? "\uE8BB"
                        : i == -1 ? "\uE921"
                        : full ? "\uE923"
                        : "\uE922",
                    r,
                    13,
                    white,
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
                Hit(
                    r,
                    delegate
                    {
                        if (j == 1)
                            Close();
                        else if (j == 0)
                            Expand(false);
                        else if (closeToTray)
                            Hide();
                        else
                            WindowState = FormWindowState.Minimized;
                    }
                );
            }
        }

        void PaintWindows(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (
                !HideAd
                && navExtra == extraY
                && new Rectangle(14, 427 + navExtra, 176, 99).Contains(e.ClipRectangle)
            )
            {
                PaintBanner(g);
                return;
            }
            long now = loop.ElapsedMilliseconds;
            switchStep = 1 - Math.Exp(-(switching ? Math.Min(80, now - lastSwitchFrame) : 16) / 54.0);
            lastSwitchFrame = now;
            switching = false;
            hits.Clear();
            g.Clear(bg);
            using (var brush = new SolidBrush(side))
                g.FillRectangle(brush, 0, 0, 204, vh + extraY);
            PaintBrand(g, false);
            Txt(g, "НАСТРОЙКИ", new Rectangle(24, 91, 170, 28), 12, muted, true);
            if (navExtra > extraY)
            {
                navExtra = extraY;
                SeeTab();
            }
            var navState = g.Save();
            g.SetClip(new Rectangle(0, 127, 204, navHeight));
            Fill(g, new Rectangle(13, 127 - scroll + (int)(nav * 57), 178, 48), 13, C(0x25403f));
            for (int i = 0; i < tabs.Length; i++)
            {
                int j = i;
                var r = new Rectangle(13, 127 - scroll + i * 57, 178, 48);
                if (r.Contains(pointer) && tab != i)
                    Fill(g, r, 13, C(0x242b37));
                var c = tab == i ? mint : muted;
                if (i == 4)
                    FolderMark(g, 29, r.Y + 18, 18, c);
                else
                    Txt(g, glyph[i], new Rectangle(22, r.Y, 33, 48), 18, c, false, 1, "Segoe MDL2 Assets");
                Txt(g, tabs[i], new Rectangle(59, r.Y, 132, 48), 15, c, true);
                var visible = Rectangle.Intersect(r, new Rectangle(0, 127, 193, navHeight));
                if (!visible.IsEmpty)
                    Hit(
                        visible,
                        delegate
                        {
                            SelectTab(j);
                        }
                    );
            }
            if (maxScroll > 0)
            {
                Fill(g, new Rectangle(196, 127, 4, navHeight), 2, C(0x282f3e));
                Fill(g, Thumb, 2, C(0x586579));
            }
            g.Restore(navState);
            if (!HideAd)
            {
                PaintBanner(g);
                Hit(new Rectangle(14, 427 + navExtra, 176, 99), SponsorLink);
            }
            var footer = g.Save();
            g.TranslateTransform(0, navExtra);
            Fill(g, new Rectangle(22, 548, 9, 9), 5, app.paused ? C(0xffbf7c) : mint);
            Txt(
                g,
                app.paused ? "Панель на паузе" : "Панель активна",
                new Rectangle(37, 536, 160, 32),
                14,
                white
            );
            Txt(g, "WinTool   /   " + RunningVersion.ToString(3), new Rectangle(20, 566, 163, 24), 13, muted);
            if (app.Outdated)
                Txt(g, "Старая версия", new Rectangle(20, 587, 165, 22), 13, C(0xffc279), true);
            g.Restore(footer);
            string heading = tab == 1 && gamePage ? "Мониторинг   /   FPS и пинг" : tabs[tab];
            string helper;
            switch (tab)
            {
                case 0:
                    helper = PanelText.Taskbar(BarState);
                    break;
                case 1:
                    var side = stats.side;
                    helper = gamePage
                        ? PanelText.Frames(side.Snapshot, side.target, side.enabled && stats.enabled)
                        : PanelText.Monitor(stats.enabled, stats.Data, stats.mask);
                    break;
                case 4:
                    helper = app.folderMode
                        ? "Откройте папку на рабочем столе. Enter — Проводник, F5 — обновить."
                        : "Включите островки для быстрого просмотра папок рабочего стола.";
                    break;
                case 5:
                    helper = PanelText.Playback(app.music.Snapshot);
                    break;
                default:
                    helper = "Ctrl+Tab — следующий раздел   ·   Ctrl+Space — сменить режим";
                    break;
            }
            if (AccessibleName != heading)
                AccessibleName = heading;
            if (AccessibleDescription != helper)
                AccessibleDescription = helper;
            Txt(g, heading, new Rectangle(232 + extraX / 2, 11 + extraY / 2, 455, 44), 27, white, true);
            Txt(g, helper, new Rectangle(235 + extraX / 2, 53 + extraY / 2, 555, 23), 13, muted);
            var content = g.Save();
            g.TranslateTransform(extraX / 2, extraY / 2);
            var st = g.Save();
            g.SetClip(new Rectangle(210, 73, 609, 544));
            g.TranslateTransform(0, dy);
            if (tab == 0)
                BarPage(g);
            else if (tab == 1)
            {
                if (gamePage)
                    GamePage(g);
                else
                    MonitorPage(g);
            }
            else if (tab == 2)
                VpnPage(g);
            else if (tab == 3)
                ZapPage(g);
            else if (tab == 4)
                FolderPage(g);
            else if (tab == 5)
                PlayerPage(g);
            else if (tab == 7)
                AppPage(g);
            else if (tab == 6)
                ToolsPage(g);
            else
                AboutPage(g);
            g.Restore(st);
            if (fade < 1 && previous != null)
            {
                using (var attr = new System.Drawing.Imaging.ImageAttributes())
                {
                    var matrix = new System.Drawing.Imaging.ColorMatrix();
                    matrix.Matrix33 = (float)(1 - fade);
                    attr.SetColorMatrix(matrix);
                    g.DrawImage(
                        previous,
                        new Rectangle(211, 73, 603, 539),
                        211,
                        73,
                        603,
                        539,
                        GraphicsUnit.Pixel,
                        attr
                    );
                }
            }
            PaintOptions(g);
            g.Restore(content);
            if (switching || popup != null)
                frames.Interval = quiet ? 65 : 15;
            if (!frames.Enabled)
                SyncTimers();
            if (ClientSize == new Size(vw, vh))
                using (var border = Round(new Rectangle(1, 1, vw - 3, vh - 3), 36))
                using (var pen = new Pen(C(0x384050)))
                    g.DrawPath(pen, border);
        }

        TaskbarState BarState
        {
            get { return new TaskbarState(app.paused, app.centered, app.groupTray, app.folded); }
        }

        void BarPage(Graphics g)
        {
            Section(g, 83, 104);
            using (var p = Round(new Rectangle(234, 83, 558, 104), 36))
            using (
                var b = new LinearGradientBrush(
                    new Rectangle(234, 83, 558, 104),
                    C(0x1b4051),
                    C(0x3a375a),
                    20f
                )
            )
                g.FillPath(b, p);
            var bar = BarState;
            int px =
                bar.Paused ? 252
                : bar.Centered ? 380
                : 372;
            if (!app.paused)
            {
                int w = 40 + (app.showVPN ? 44 : 0) + (app.showZap ? 40 : 0);
                var quick = new Rectangle(px - w - 9, 109, w, 52);
                Fill(g, quick, 24, app.colors[app.tint]);
                if (app.showVPN)
                    Txt(
                        g,
                        "VPN",
                        new Rectangle(quick.Left, 109, 44, 52),
                        Math.Min(18, 14 * app.iconScale / 100),
                        white,
                        true,
                        1
                    );
                DrawHammer(g, quick.Right - 20, 135, Math.Min(32, 23 * app.iconScale / 100), white);
                if (app.showZap)
                    DrawLock(
                        g,
                        quick.Right - 60,
                        135,
                        Math.Min(60, 40 * app.iconScale / 100),
                        app.zapRunning ? 1 : 0,
                        app.zapRunning ? mint : white
                    );
            }
            if (app.background)
                Fill(
                    g,
                    new Rectangle(px, 109, 270, 52),
                    26,
                    Color.FromArgb(app.alpha * 255 / 100, app.colors[app.tint])
                );
            string[] sym = { "\uE782", "\uE721", "\uE8B7", "\uE774", "\uE713", "\uE756" };
            for (int i = 0; i < 6; i++)
            {
                if (i == 0)
                {
                    for (int j = 0; j < 4; j++)
                        g.FillRectangle(Brushes.White, px + 22 + j % 2 * 10, 126 + j / 2 * 10, 8, 8);
                }
                else if (i == 2)
                    FolderMark(g, px + 105, 128, 20, accents[3]);
                else
                    Txt(
                        g,
                        sym[i],
                        new Rectangle(px + 11 + 42 * i, 109, 40, 52),
                        20,
                        i < 2 ? white : accents[i],
                        false,
                        1,
                        "Segoe MDL2 Assets"
                    );
            }
            int ax = bar.Grouped ? px + 280 : 654;
            Fill(
                g,
                new Rectangle(ax, 109, bar.Folded ? 52 : 126, 52),
                26,
                Color.FromArgb(app.alpha * 255 / 100, app.colors[app.tint])
            );
            Txt(
                g,
                bar.Folded ? "\uE76C" : "\uE76B",
                new Rectangle(ax + 3, 109, 42, 52),
                14 * app.iconScale / 100,
                white,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            if (!bar.Folded)
                Txt(
                    g,
                    "\uE767   \uE701   \uE823",
                    new Rectangle(ax + 36, 109, 86, 52),
                    14,
                    white,
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
            if (bar.Paused)
                Button(
                    g,
                    543,
                    116,
                    203,
                    "Возобновить",
                    delegate
                    {
                        app.pause.Checked = false;
                    },
                    true
                );
            Section(g, 199, 147);
            Toggle(
                g,
                248,
                205,
                252,
                "Центрировать значки",
                app.centered,
                delegate
                {
                    app.centered = !app.centered;
                    app.Save();
                }
            );
            if (SystemInformation.MonitorCount == 1)
                Txt(g, "Один экран · авторазмер", new Rectangle(515, 205, 252, 42), 14, mint);
            else
                Toggle(
                    g,
                    506,
                    205,
                    271,
                    "Только основной экран",
                    app.single,
                    delegate
                    {
                        app.single = !app.single;
                        app.Save();
                    }
                );
            Toggle(
                g,
                248,
                248,
                252,
                "Прозрачная панель",
                app.clearPanel,
                delegate
                {
                    app.clearPanel = !app.clearPanel;
                    app.Save();
                }
            );
            Toggle(
                g,
                506,
                248,
                271,
                "Системные значки",
                app.groupTray,
                delegate
                {
                    app.groupTray = !app.groupTray;
                    app.Save();
                }
            );
            Button(
                g,
                250,
                294,
                220,
                app.autoHideBar ? "Закрепить панель" : "Скрывать панель",
                app.ChangeAutoHide,
                true,
                36
            );
            Toggle(g, 506, 292, 271, "Пуск и поиск по центру", app.customStart, app.ToggleStartStyle);
            Section(g, 358, 243);
            Toggle(
                g,
                248,
                366,
                224,
                "Фон островков",
                app.background,
                delegate
                {
                    app.background = !app.background;
                    app.Save();
                }
            );
            Palette(
                g,
                505,
                370,
                256,
                app.tint,
                delegate(int i)
                {
                    app.tint = i;
                    app.Save();
                }
            );
            Txt(g, "Отступ", new Rectangle(255, 412, 84, 30), 14, muted);
            Button(
                g,
                328,
                411,
                32,
                "−",
                delegate
                {
                    app.pad = Math.Max(0, app.pad - 1);
                    app.Save();
                },
                false,
                30
            );
            Txt(g, app.pad + " px", new Rectangle(362, 411, 68, 30), 14, white, true, 1);
            Button(
                g,
                434,
                411,
                32,
                "+",
                delegate
                {
                    app.pad = Math.Min(50, app.pad + 1);
                    app.Save();
                },
                false,
                30
            );
            ScaleRow(
                g,
                463,
                "Значки WinTool",
                app.iconScale,
                delegate(int n)
                {
                    app.iconScale = n;
                    app.Save();
                }
            );
            SliderRow(
                g,
                530,
                "Непрозрачность",
                app.alpha,
                0,
                100,
                " %",
                delegate(int v)
                {
                    app.alpha = v;
                    app.Save();
                }
            );
        }

        void MonitorPage(Graphics g)
        {
            Section(g, 83, 98);
            for (int i = 0; i < 4; i++)
            {
                int bit = 1 << i;
                var r = new Rectangle(244 + i * 137, 93, 127, 78);
                bool on = (stats.mask & bit) != 0;
                Fill(g, r, 13, on ? C(0x2a3445) : bg);
                Txt(
                    g,
                    new[] { "CPU", "GPU", "RAM", "SSD" }[i],
                    new Rectangle(r.X + 10, 100, 75, 24),
                    13,
                    on ? PerfIsland.inkColors[i] : muted,
                    true
                );
                Txt(
                    g,
                    on ? "\uE73E" : "\uE739",
                    new Rectangle(r.Right - 31, 99, 23, 24),
                    13,
                    on ? PerfIsland.inkColors[i] : muted,
                    false,
                    1,
                    "Segoe MDL2 Assets"
                );
                var v = stats.Data;
                string s =
                    v == null ? "Замер…"
                    : v[i] < 0 ? "Нет данных"
                    : Math.Round(v[i]) + "%";
                Txt(
                    g,
                    on ? s : "Выкл.",
                    new Rectangle(r.X + 9, 122, 108, 41),
                    on && (v == null || v[i] < 0) ? 15 : 24,
                    on ? white : muted,
                    true
                );
                Hit(
                    r,
                    delegate
                    {
                        if (stats.mask != bit)
                        {
                            stats.mask ^= bit;
                            stats.Apply();
                        }
                    }
                );
            }
            Section(g, 194, 147);
            Button(g, 521, 206, 125, "Вернуть", stats.Recover);
            Button(
                g,
                654,
                206,
                116,
                "FPS и пинг",
                delegate
                {
                    gamePage = true;
                }
            );
            Toggle(
                g,
                248,
                203,
                262,
                "Показывать мониторинг",
                stats.enabled,
                delegate
                {
                    stats.enabled = !stats.enabled;
                    if (stats.enabled)
                        stats.bubble = false;
                    stats.Apply();
                }
            );

            Toggle(
                g,
                248,
                248,
                258,
                "Поверх окон",
                stats.above,
                delegate
                {
                    stats.above = !stats.above;
                    stats.Apply();
                }
            );
            Toggle(
                g,
                517,
                248,
                260,
                "Мини-графики",
                stats.graphs,
                delegate
                {
                    stats.graphs = !stats.graphs;
                    stats.Apply();
                }
            );
            Toggle(
                g,
                248,
                290,
                530,
                "Закрепить и пропускать клики в игру",
                stats.locked,
                delegate
                {
                    stats.locked = !stats.locked;
                    stats.Apply();
                }
            );
            Section(g, 354, 246);
            SelectBox(
                g,
                256,
                364,
                158,
                "Вид",
                new[] { "В ряд", "В столбец", "Сетка 2 × 2" },
                stats.mode,
                delegate(int i)
                {
                    stats.mode = i;
                    stats.Apply();
                }
            );
            Palette(
                g,
                431,
                364,
                158,
                stats.theme,
                delegate(int i)
                {
                    stats.theme = i;
                    stats.Apply();
                }
            );
            ScreenBox(
                g,
                606,
                364,
                161,
                stats.anchor,
                delegate(Screen s)
                {
                    var r = s.WorkingArea;
                    stats.anchor = new Point(r.Right - stats.Width - 20, r.Top + 55);
                    stats.enabled = true;
                    stats.bubble = false;
                    stats.Apply();
                }
            );
            ScaleRow(
                g,
                439,
                "Размер островка",
                stats.scale,
                delegate(int i)
                {
                    stats.scale = i;
                    stats.Apply();
                }
            );
            SliderRow(
                g,
                497,
                "Непрозрачность",
                stats.opacity,
                25,
                100,
                " %",
                delegate(int i)
                {
                    stats.opacity = i;
                    stats.Apply();
                }
            );
            Txt(g, "Интервал", new Rectangle(254, 556, 130, 33), 14, muted);
            for (int i = 0; i < 4; i++)
            {
                int j = i;
                Button(
                    g,
                    392 + i * 96,
                    557,
                    87,
                    new[] { "0,5 с", "1 с", "2 с", "5 с" }[i],
                    delegate
                    {
                        stats.rate = j;
                        stats.Apply();
                    },
                    stats.rate == i,
                    30
                );
            }
        }

        int scroll;
        bool scrollDrag;
        int scrollOffset;
        bool reduced,
            quiet,
            closeToTray;
        bool HideAd
        {
            get { return tab == 7 || Sponsored(catalog); }
        }
        int navExtra;
        int navHeight
        {
            get { return (HideAd ? 405 : 293) + navExtra; }
        }
        int maxScroll
        {
            get { return Math.Max(0, tabs.Length * 57 - 9 - navHeight); }
        }
        Rectangle Thumb
        {
            get
            {
                int h = navHeight * navHeight / (tabs.Length * 57 - 9);
                return new Rectangle(196, 127 + scroll * (navHeight - h) / Math.Max(1, maxScroll), 4, h);
            }
        }

        void SeeTab()
        {
            scroll = Math.Max(
                0,
                Math.Min(maxScroll, Math.Min(tab * 57, Math.Max(scroll, tab * 57 + 48 - navHeight)))
            );
        }

        void SetOption(string option, bool value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(prefs))
                k.SetValue(option, value ? 1 : 0);
        }

        void SetAuto()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(runKey))
                {
                    if (!auto)
                        key.SetValue(NameApp, "\"" + Application.ExecutablePath + "\" --silent");
                    else
                        key.DeleteValue(NameApp, false);
                    auto = !auto;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, NameApp);
            }
        }

        void PlayerPage(Graphics g)
        {
            var m = app.music;
            Section(g, 83, 154);
            m.Preview(g);
            Section(g, 249, 125);
            Toggle(
                g,
                248,
                255,
                269,
                "Показывать плеер",
                m.enabled,
                delegate
                {
                    m.enabled = !m.enabled;
                    m.Apply();
                }
            );
            Toggle(
                g,
                520,
                255,
                257,
                "Поверх окон",
                m.above,
                delegate
                {
                    m.above = !m.above;
                    m.Apply();
                }
            );
            SelectBox(
                g,
                256,
                295,
                242,
                "Источник",
                m.sources,
                m.source,
                delegate(int i)
                {
                    m.SetSource(i);
                }
            );
            Toggle(g, 511, 288, 266, "Компактный вид", m.compact, m.ToggleCompact);
            if (!m.Remote)
                Toggle(
                    g,
                    511,
                    325,
                    266,
                    "Повтор списка",
                    m.loop,
                    delegate
                    {
                        m.loop = !m.loop;
                        m.Apply();
                    }
                );
            else
                Txt(g, "Управление через Windows", new Rectangle(522, 327, 244, 34), 14, muted);
            Section(g, 386, 215);
            Palette(
                g,
                256,
                393,
                161,
                m.theme,
                delegate(int i)
                {
                    m.theme = i;
                    m.Apply();
                }
            );
            Palette(
                g,
                429,
                393,
                158,
                m.accent,
                delegate(int i)
                {
                    m.accent = i;
                    m.Apply();
                },
                true
            );
            ScreenBox(
                g,
                600,
                393,
                166,
                m.anchor,
                delegate(Screen screen)
                {
                    var r = screen.WorkingArea;
                    m.anchor = new Point(r.Right - m.Width - 24, r.Top + 132);
                    m.enabled = true;
                    m.Apply();
                }
            );
            int py = m.compact ? 131 : 93;
            if (!m.compact)
            {
                Hit(
                    new Rectangle(420, py + 68, 31, 31),
                    delegate
                    {
                        m.Mode(6);
                    }
                );
                Hit(
                    new Rectangle(569, py + 68, 31, 31),
                    delegate
                    {
                        m.Mode(7);
                    }
                );
            }
            Hit(new Rectangle(360, py + 8, 42, 42), m.Pick);
            Hit(new Rectangle(632, py + 8, 37, 41), m.ToggleCompact);
            if (!m.compact && m.Level >= 0)
                Hit(
                    new Rectangle(387, py + 102, 233, 24),
                    delegate
                    {
                        slide = delegate(int mouse)
                        {
                            m.SetLevel((int)Math.Round((mouse - 394) * 100.0 / 218));
                        };
                        Capture = true;
                        slide(pointer.X);
                    }
                );
            Button(g, 256, 469, 76, "Файлы", m.Pick, false, 30);
            Button(g, 339, 469, 80, "Папка", m.PickFolder, false, 30);
            int level = m.Level;
            if (level < 0)
                Txt(g, "Нет доступной аудиосессии", new Rectangle(428, 467, 336, 32), 14, muted);
            else
            {
                Txt(g, "Громкость", new Rectangle(430, 467, 92, 32), 14, muted);
                int filled = 180 * level / 100;
                Fill(g, new Rectangle(520, 481, 180, 5), 3, C(0x41495a));
                Fill(g, new Rectangle(520, 481, filled, 5), 3, mint);
                Fill(g, new Rectangle(514 + filled, 477, 13, 13), 7, mint);
                Txt(g, level + " %", new Rectangle(706, 467, 58, 32), 13, mint, true, 2);
                Hit(
                    new Rectangle(510, 469, 199, 30),
                    delegate
                    {
                        slide = delegate(int mouse)
                        {
                            m.SetLevel((int)Math.Round((mouse - 520) * 100.0 / 180));
                        };
                        Capture = true;
                        slide(pointer.X);
                    }
                );
            }
            ScaleRow(
                g,
                499,
                "Размер островка",
                m.scale,
                delegate(int n)
                {
                    m.scale = n;
                    m.Apply();
                }
            );
            SliderRow(
                g,
                544,
                "Непрозрачность",
                m.opacity,
                25,
                100,
                " %",
                delegate(int n)
                {
                    m.opacity = n;
                    m.Apply();
                }
            );
        }

        void GamePage(Graphics g)
        {
            var b = stats.side;
            Section(g, 83, 170);
            Toggle(
                g,
                248,
                92,
                530,
                "Островок FPS и пинга рядом с мониторингом",
                b.enabled,
                delegate
                {
                    b.enabled = !b.enabled;
                    if (b.enabled)
                        stats.enabled = true;
                    stats.Apply();
                }
            );
            SelectBox(
                g,
                256,
                147,
                244,
                "Адрес для пинга",
                new[]
                {
                    "Мой роутер",
                    "Cloudflare · 1.1.1.1",
                    "Google · 8.8.8.8",
                    "Игра · TCP RTT",
                    "Хост партии · IP",
                },
                b.target,
                delegate(int i)
                {
                    if (i == 4)
                        b.ChooseHost(this);
                    else
                    {
                        b.target = i;
                        stats.Apply();
                    }
                }
            );
            Button(g, 520, 176, 245, b.Running ? "Остановить FPS" : "Запустить FPS", b.ToggleFrames, true);
            Section(g, 267, 166);
            Txt(g, b.note, new Rectangle(255, 280, 505, 39), 16, white, true);
            Txt(
                g,
                "Для трассировки кадров PresentMon нужны права администратора.",
                new Rectangle(255, 321, 515, 32),
                14,
                muted
            );
            Txt(
                g,
                "TCP — задержка активного соединения, без UDP и ретрансляторов Steam.",
                new Rectangle(255, 353, 515, 30),
                14,
                muted
            );
            Txt(
                g,
                b.target == 4
                    ? "Хост партии · " + b.hostIp
                    : "Для точного выбора адреса укажите IP хоста партии.",
                new Rectangle(255, 384, 515, 30),
                14,
                muted
            );
            Button(
                g,
                235,
                455,
                225,
                "К мониторингу",
                delegate
                {
                    gamePage = false;
                }
            );
            Button(
                g,
                483,
                455,
                275,
                "Указать IP хоста",
                delegate
                {
                    b.ChooseHost(this);
                }
            );
        }

        bool gamePage;
        readonly bool installedCopy = InstalledProduct() != null;

        void AppPage(Graphics g)
        {
            Section(g, 83, 219);
            Toggle(g, 248, 87, 530, "Запускать при входе в Windows", auto, SetAuto);
            Toggle(
                g,
                248,
                129,
                530,
                "Уменьшить движение в меню, папках и плеере",
                reduced,
                delegate
                {
                    reduced = !reduced;
                    SetOption("ReduceMotion", reduced);
                }
            );
            Toggle(
                g,
                248,
                171,
                530,
                "Экономичный режим интерфейса",
                quiet,
                delegate
                {
                    quiet = !quiet;
                    SetOption("Economy", quiet);
                    refresh.Interval = quiet ? 1800 : 800;
                    frames.Interval = quiet ? 65 : 33;
                    app.timer.Interval = quiet ? 65 : 40;
                }
            );
            Toggle(
                g,
                248,
                213,
                530,
                "Скрывать настройки в трей при сворачивании",
                closeToTray,
                delegate
                {
                    closeToTray = !closeToTray;
                    SetOption("HideToTray", closeToTray);
                }
            );
            Toggle(
                g,
                248,
                255,
                530,
                "Автообновление с GitHub",
                app.autoUpdate,
                delegate
                {
                    app.autoUpdate = !app.autoUpdate;
                    SetOption("AutoUpdate", app.autoUpdate);
                    if (app.autoUpdate)
                        app.CheckReleases(false);
                }
            );
            const int actionX = 552,
                actionWidth = 218;
            Section(g, 308, 48);
            Txt(g, "Снимки экрана", new Rectangle(256, 308, 282, 22), 13, white, true);
            string path = app.toolsHub.shots;
            Txt(
                g,
                path.Length > 39 ? "…" + path.Substring(path.Length - 38) : path,
                new Rectangle(256, 327, 286, 23),
                12,
                muted
            );
            Button(
                g,
                actionX,
                313,
                actionWidth,
                "Выбрать папку",
                delegate
                {
                    using (
                        var dialog = new FolderBrowserDialog
                        {
                            Description = "Куда сохранять снимки области",
                            SelectedPath = path,
                        }
                    )
                    {
                        if (dialog.ShowDialog(this) == DialogResult.OK)
                        {
                            app.toolsHub.shots = dialog.SelectedPath;
                            StoreTool("ScreenFolder", dialog.SelectedPath);
                        }
                    }
                }
            );
            Section(g, 362, 59);
            Txt(
                g,
                app.updateStatus ?? "Проверка обновлений",
                new Rectangle(256, 373, 286, 36),
                13,
                app.Outdated ? mint : muted
            );
            Button(
                g,
                actionX,
                373,
                actionWidth,
                app.updateBusy ? "Проверяю…"
                    : app.Outdated && !app.updated ? "Обновить"
                    : "Проверить",
                delegate
                {
                    app.CheckReleases(app.Outdated);
                }
            );
            Button(g, 234, 430, 558, "Выйти и вернуть панель", app.Quit);
            Section(g, 478, 66);
            Txt(
                g,
                installedCopy ? "Удаление All in Windows" : "Сброс All in Windows",
                new Rectangle(256, 479, 290, 31),
                16,
                C(0xff9fa9),
                true
            );
            Txt(
                g,
                installedCopy ? "Будут удалены ярлыки и настройки." : "Будут удалены настройки приложения.",
                new Rectangle(256, 506, 286, 30),
                14,
                muted
            );
            Button(
                g,
                actionX,
                492,
                actionWidth,
                installedCopy ? "Удалить All in Windows…" : "Сбросить и выйти…",
                app.Uninstall
            );
        }

        const string bot = "https://t.me/DvaOdinVPN_bot?start=ad_laPe7RRj";

        void SponsorLink()
        {
            try
            {
                using (
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo(bot) { UseShellExecute = true }
                    )
                ) { }
            }
            catch
            {
                MessageBox.Show("Не удалось открыть Telegram.", NameApp);
            }
        }

        string copied = "";
        readonly System.Diagnostics.Stopwatch copyTime = new System.Diagnostics.Stopwatch();

        void Contact(Graphics g, int y, string channel, string nick, Color ink)
        {
            Txt(g, channel, new Rectangle(258, y, 185, 39), 14, muted);
            Rectangle link = new Rectangle(582, y, 182, 39);
            bool on = link.Contains(pointer),
                ok = copyTime.IsRunning && copyTime.ElapsedMilliseconds < 1800 && copied == nick;
            if (on)
                Fill(g, link, 10, C(0x2c3546));
            Txt(g, ok ? "Скопировано" : nick, new Rectangle(585, y, 145, 39), 15, ok ? mint : ink, true, 2);
            Txt(
                g,
                ok ? "\uE73E" : "\uE8C8",
                new Rectangle(729, y, 31, 39),
                14,
                ok ? mint : ink,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            Hit(
                link,
                delegate
                {
                    try
                    {
                        Clipboard.SetText(nick);
                        copied = nick;
                        copyTime.Restart();
                        Invalidate();
                    }
                    catch (Exception)
                    {
                        MessageBox.Show("Не удалось скопировать контакт.", NameApp);
                    }
                }
            );
        }

        void Developer(Graphics g, int x, string name, string role, Color ink)
        {
            Fill(g, new Rectangle(x, 187, 272, 82), 18, card);
            Fill(g, new Rectangle(x + 18, 207, 42, 42), 21, Color.FromArgb(34, ink));
            Txt(
                g,
                name.Substring(0, 1).ToUpperInvariant(),
                new Rectangle(x + 18, 206, 42, 42),
                20,
                ink,
                true,
                1
            );
            Txt(g, name, new Rectangle(x + 72, 197, 186, 34), 20, white, true);
            Txt(g, role, new Rectangle(x + 73, 230, 186, 26), 14, muted);
        }

#if WINTOOL_TEST
        public string lastRepository;
#endif

        void OpenRepository(string repo)
        {
            string url = "https://github.com/" + repo;
#if WINTOOL_TEST
            lastRepository = url;
#else
            try
            {
                using (
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }
                    )
                ) { }
            }
            catch
            {
                MessageBox.Show("Не удалось открыть репозиторий на GitHub.", NameApp);
            }
#endif
        }

        void Integration(Graphics g, int y, string title, string repo, string provider, Color ink)
        {
            var row = new Rectangle(246, y, 534, 60);
            if (row.Contains(pointer))
                Fill(g, row, 11, C(0x2c3546));
            Txt(g, title, new Rectangle(258, y + 2, 261, 27), 15, white, true);
            Txt(g, repo, new Rectangle(258, y + 27, 280, 26), 14, ink);
            Txt(
                g,
                "Владелец · " + repo.Split('/')[0],
                new Rectangle(522, y + (provider == null ? 16 : 3), 206, 27),
                13,
                muted,
                false,
                2
            );
            if (provider != null)
                Txt(g, "Поставщик · " + provider, new Rectangle(526, y + 28, 202, 25), 13, muted, false, 2);
            Txt(g, "\uE8A7", new Rectangle(735, y, 32, 60), 15, ink, false, 1, "Segoe MDL2 Assets");
            Hit(
                row,
                delegate
                {
                    OpenRepository(repo);
                }
            );
        }

        void AboutPage(Graphics g)
        {
            if (copyTime.ElapsedMilliseconds >= 1800)
                copyTime.Reset();
            var box = new Rectangle(234, 83, 558, 92);
            using (var path = Round(box, 36))
            using (var fill = new LinearGradientBrush(box, C(0x194547), C(0x272944), 18f))
                g.FillPath(fill, path);
            Fill(g, new Rectangle(254, 102, 54, 54), 16, C(0x17232e));
            DrawHammer(g, box.X + 47, box.Y + 46, 34, white);
            Txt(g, "All in Windows", new Rectangle(321, 92, 275, 42), 29, white, true);
            Txt(
                g,
                "Версия " + RunningVersion.ToString(3) + (app.Outdated ? " · Старая версия" : ""),
                new Rectangle(323, 132, 264, 27),
                14,
                mint
            );
            Fill(g, new Rectangle(620, 109, 144, 40), 12, Color.FromArgb(23, 255, 255, 255));
            for (int j = 0; j < 4; j++)
                g.FillRectangle(Brushes.White, 636 + j % 2 * 8, 122 + j / 2 * 8, 7, 7);
            Txt(g, "Windows 10", new Rectangle(659, 109, 102, 40), 15, white, true);
            Developer(g, 234, "Lorin", "Автор проекта", mint);
            Developer(g, 520, "tapokhd", "Соавтор", accents[1]);
            Section(g, 281, 116);
            Txt(g, "Поддерживаемые интеграции", new Rectangle(257, 290, 400, 32), 17, white, true);
            Txt(g, "GitHub", new Rectangle(661, 290, 101, 32), 13, muted, false, 2);
            Integration(g, 324, "Zapret", "Flowseal/zapret-discord-youtube", null, mint);
            Section(g, 409, 134);
            Txt(g, "Связь с разработчиками", new Rectangle(257, 415, 264, 32), 17, white, true);
            Txt(
                g,
                "Нажмите на ник, чтобы скопировать",
                new Rectangle(511, 415, 254, 32),
                12,
                muted,
                false,
                2
            );
            Contact(g, 449, "Discord", "lorin33", mint);
            Fill(g, new Rectangle(260, 491, 504, 1), 1, C(0x343b4b));
            Contact(g, 496, "Telegram", "@tapokhd", accents[1]);
            Section(g, 553, 60);
            Txt(g, "Спонсор проекта", new Rectangle(256, 557, 277, 22), 13, muted);
            Txt(g, "21VPN", new Rectangle(256, 576, 258, 30), 19, white, true);
            Button(g, 555, 564, 218, "Открыть в Telegram", SponsorLink);
        }

        Catalog catalog;
        int provider,
            server;
        bool loading,
            updatingIp;
        string vpnNote = "",
            flowNote = "";
        FlowOptions flow;

        void LoadPage()
        {
            app.music.Observe(tab == 5 && Visible);
            if (tab == 2 && !loading && catalog == null)
                vpnNote = "Нажмите «Обновить», чтобы прочитать подписки VPN.";
            if (tab == 3)
                ReadFlow();
        }

        void ReadFlow()
        {
            try
            {
                flow = new FlowOptions(app.zap);
            }
            catch (Exception e)
            {
                flow = null;
                flowNote = e.Message;
            }
            ReloadQuality();
        }

        void EditFlow(Action change)
        {
            if (updatingIp)
                return;
            try
            {
                change();
                flowNote = "Настройки сохранены. Применятся при следующем запуске Zapret.";
            }
            catch (Exception ex)
            {
                flowNote = ex.Message;
            }
            ReadFlow();
            Invalidate();
        }

        void UpdateList()
        {
            if (updatingIp || flow == null)
                return;
            var options = flow;
            if (
                options.ipMode != 0
                && MessageBox.Show(
                    this,
                    "Загрузка включит режим «По списку». Обновить IPSet?",
                    NameApp,
                    MessageBoxButtons.YesNo
                ) != DialogResult.Yes
            )
                return;
            updatingIp = true;
            flowNote = "Загружаем IPSet из репозитория Flowseal…";
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    string note;
                    try
                    {
                        note = "IPSet обновлён. Адресов и сетей в списке — " + options.UpdateIp() + ".";
                    }
                    catch (Exception e)
                    {
                        note = "Ошибка обновления. " + e.Message;
                    }
                    try
                    {
                        BeginInvoke(
                            new Action(
                                delegate
                                {
                                    updatingIp = false;
                                    flowNote = note;
                                    ReadFlow();
                                    Invalidate();
                                }
                            )
                        );
                    }
                    catch (InvalidOperationException) { }
                }
            );
        }

        void ZapPage(Graphics g)
        {
            Section(g, 83, 165);
            Toggle(
                g,
                248,
                89,
                530,
                "Замок Zapret слева от «Пуска»",
                app.showZap,
                delegate
                {
                    app.showZap = !app.showZap;
                    app.SaveExtras();
                }
            );
            string status =
                app.ZapBusy ? (app.stopping ? "Выключаем…" : "Запускаем…")
                : app.zapRunning ? "Работает   ·   " + app.zapTitle
                : "Выключен";
            Txt(g, status, new Rectangle(255, 131, 344, 32), 15, app.zapRunning ? mint : muted, true);
            Button(
                g,
                608,
                130,
                158,
                app.zapRunning ? "Выключить" : "Включить",
                delegate
                {
                    if (app.zapReady)
                        app.Connect(false);
                    else
                        PickFile(false);
                },
                true,
                33
            );
            if (flow != null && flow.strategies.Length > 0)
            {
                int idx = Math.Max(
                    0,
                    Array.FindIndex(
                        flow.strategies,
                        delegate(string s)
                        {
                            return String.Equals(
                                s,
                                Path.GetFileName(app.zap),
                                StringComparison.OrdinalIgnoreCase
                            );
                        }
                    )
                );
                SelectBox(
                    g,
                    256,
                    166,
                    337,
                    "Стратегия · HTTP " + (quality.stamp ?? "нет данных"),
                    flow.strategies,
                    idx,
                    delegate(int i)
                    {
                        app.zap = Path.Combine(flow.root, flow.strategies[i]);
                        app.SaveExtras();
                        flowNote = "Стратегия выбрана для следующего запуска.";
                        app.testStatus = "";
                    },
                    Strategy
                );
            }
            else
                Txt(g, "Укажите general*.bat", new Rectangle(256, 174, 320, 48), 15, muted);
            Button(
                g,
                608,
                195,
                158,
                "Сменить путь",
                delegate
                {
                    if (!updatingIp)
                        PickFile(false);
                }
            );
            Section(g, 259, 204);
            if (flow != null)
            {
                SelectBox(
                    g,
                    256,
                    270,
                    244,
                    "Игровой фильтр",
                    new[] { "Выключен", "TCP и UDP", "Только TCP", "Только UDP" },
                    flow.gameMode,
                    delegate(int i)
                    {
                        EditFlow(
                            delegate
                            {
                                flow.SetGame(i);
                            }
                        );
                    }
                );
                SelectBox(
                    g,
                    521,
                    270,
                    245,
                    "YouTube WS",
                    new[] { "Выключен", "ws-disorder", "ws-disorder2", "ws-fake" },
                    flow.wsMode,
                    delegate(int i)
                    {
                        EditFlow(
                            delegate
                            {
                                flow.SetWS(i);
                            }
                        );
                    }
                );
                SelectBox(
                    g,
                    256,
                    347,
                    244,
                    "Фильтр IPSet",
                    new[] { "По списку  ·  " + flow.lines, "Ни одного IP", "Все IP" },
                    flow.ipMode,
                    delegate(int i)
                    {
                        EditFlow(
                            delegate
                            {
                                flow.SetIp(i);
                            }
                        );
                    }
                );
                Button(g, 521, 376, 245, updatingIp ? "Загрузка…" : "Обновить IPSet", UpdateList);
                Toggle(
                    g,
                    248,
                    417,
                    530,
                    "Проверять обновления Flowseal при запуске",
                    flow.updates,
                    delegate
                    {
                        EditFlow(flow.SetAuto);
                    }
                );
            }
            else
                Txt(
                    g,
                    "Выберите папку Flowseal через «Сменить путь».",
                    new Rectangle(250, 300, 526, 90),
                    15,
                    muted,
                    false,
                    1
                );
            Section(g, 474, 126);
            string note =
                app.testStatus != "" ? app.testStatus
                : flowNote != "" ? flowNote
                : quality.best != null ? "Лучший результат · " + quality.best
                : Path.GetDirectoryName(app.zap);
            Txt(g, note, new Rectangle(252, 481, 520, 36), 14, muted);
            Button(
                g,
                256,
                535,
                280,
                app.testingFlow ? "Идёт тест…" : "Проверить все BAT",
                delegate
                {
                    if (flow == null)
                        PickFile(false);
                    else if (!updatingIp)
                        app.RunQuality(flow);
                }
            );
            Button(
                g,
                546,
                535,
                220,
                "Меню service.bat",
                delegate
                {
                    if (app.zapReady)
                        Launch(Path.Combine(Path.GetDirectoryName(app.zap), "service.bat"), "", true);
                    else
                        PickFile(false);
                }
            );
        }

        void Scan(HappRow choice, bool connect, bool passive = false, bool ping = false)
        {
            if (loading || !app.happReady || ClientId(app.happ) != 0)
                return;
            string file = app.happ;
            loading = true;
            popup = null;
            int request = passive ? 0 : System.Threading.Interlocked.Increment(ref happAction);
            vpnNote =
                ping ? "Happ проверяет пинг серверов…"
                : choice == null ? "Читаем список серверов…"
                : choice.header ? "Раскрываем подписку…"
                : "Проверяем выбранный сервер…";
            Invalidate();
            System.Threading.ThreadPool.QueueUserWorkItem(
                delegate
                {
                    Catalog result = null;
                    string note = "";
                    bool openedForScan = !passive && !HappView.Available();
                    try
                    {
                        using (var happ = new HappView(file, passive, ping))
                        {
                            if (ping)
                                happ.StartTest();
                            if (connect && app.tunnel != 0)
                                happ.SetMode(app.tunnel);
                            if (choice != null)
                                happ.Choose(choice);
                            if (choice == null)
                                result = happ.Read();
                        }
                        if (choice != null && choice.header)
                            using (var reopened = new HappView(file))
                                result = reopened.Read();
                        if (ping && result != null)
                        {
                            int best = int.MaxValue,
                                measured = 0;
                            foreach (var group in result.groups)
                            foreach (var row in group.locations)
                                if (row.latency >= 0)
                                {
                                    best = Math.Min(best, row.latency);
                                    measured++;
                                }
                            foreach (var group in result.groups)
                            foreach (var row in group.locations)
                                row.fastest = row.latency == best;
                            note =
                                measured == 0
                                    ? "Пинг показан в строках серверов Happ."
                                    : "Получено "
                                        + measured
                                        + " из "
                                        + result.Total
                                        + "   ·   Лучший пинг "
                                        + best
                                        + " мс";
                        }
                        if (result != null)
                            SaveCache(result, file);
                        if (!ping && !passive && !connect && openedForScan)
                            HideHappWindow(file, request);
                    }
                    catch (Exception e)
                    {
                        note =
                            e is IOException
                                ? ClientMessage(e.Message)
                                : "Не удалось прочитать список. Откройте главный экран VPN-клиента.";
                    }
                    try
                    {
                        BeginInvoke(
                            new Action(
                                delegate
                                {
                                    loading = false;
                                    popup = null;
                                    if (IsDisposed || app.happ != file)
                                    {
                                        if (result != null)
                                            result.Dispose();
                                        return;
                                    }
                                    if (result != null)
                                    {
                                        if (catalog != null)
                                            catalog.Dispose();
                                        catalog = result;
                                        SeeTab();
                                        provider =
                                            choice == null
                                                ? result.activeGroup
                                                : Math.Min(provider, result.groups.Count - 1);
                                        server = provider == result.activeGroup ? result.activeServer : 0;
                                    }
                                    else if (choice != null && !choice.header && note == "")
                                    {
                                        catalog.activeGroup = provider;
                                        catalog.activeServer = server;
                                        SaveCache(catalog, file);
                                        if (connect)
                                            HappCommand(file, "happ://connect");
                                        note = connect
                                            ? "Сервер выбран. Запрос отправлен в VPN-клиент."
                                            : "Сервер выбран в VPN-клиенте.";
                                    }
                                    vpnNote = note;
                                    Invalidate();
                                }
                            )
                        );
                    }
                    catch (InvalidOperationException)
                    {
                        if (result != null)
                            result.Dispose();
                    }
                }
            );
        }

        void DrawName(Graphics g, HappRow row, Rectangle r, int idx)
        {
            if (row == null)
            {
                Txt(g, "Подписка " + (idx + 1), r, 14, white);
                return;
            }
            if (row.latency >= 0)
            {
                string text = (row.fastest ? "★  " : "") + row.latency + " мс";
                var color = PingColor(row.latency);
                Txt(g, text, new Rectangle(r.Right - 105, r.Y, 102, r.Height), 14, color, true, 2);
                r.Width -= 110;
            }
            else if (row.pingLabel != null)
            {
                using (var stream = new MemoryStream(row.pingLabel))
                using (var sample = Image.FromStream(stream))
                    g.DrawImage(sample, new Rectangle(r.Right - 94, r.Y + (r.Height - 24) / 2, 88, 24));
                r.Width -= 100;
            }
            var img = row.label;
            var clip = g.Save();
            g.SetClip(r, System.Drawing.Drawing2D.CombineMode.Intersect);
            if (img.Height <= 39)
                g.DrawImage(img, r.X, r.Y + (r.Height - img.Height) / 2, img.Width, img.Height);
            else
            {
                int h = row.header ? 24 : 37;
                g.DrawImage(img, new Rectangle(r.X, r.Y + (r.Height - h) / 2, img.Width * h / img.Height, h));
            }
            g.Restore(clip);
        }

        void SetClient(string file)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(prefs))
            {
                if (ValidFile(app.happ, true))
                    key.SetValue("ClientPath" + ClientId(app.happ), app.happ);
                key.SetValue("ClientPath" + ClientId(file), file);
            }
            if (catalog != null)
                catalog.Dispose();
            catalog = null;
            provider = 0;
            app.happ = file;
            app.SaveExtras();
            LoadPage();
            Invalidate();
        }

        void VpnPage(Graphics g)
        {
            Section(g, 83, 122);
            Toggle(
                g,
                248,
                88,
                530,
                "Кнопка VPN слева от «Пуска»",
                app.showVPN,
                delegate
                {
                    app.showVPN = !app.showVPN;
                    app.SaveExtras();
                }
            );
            int client = Math.Max(0, ClientId(app.happ));
            if (client > 0)
            {
                Txt(
                    g,
                    "Кнопка на островке открывает " + vpnNames[client],
                    new Rectangle(256, 137, 510, 46),
                    17,
                    white,
                    true
                );
                Section(g, 217, 225);
                Txt(g, vpnNames[client], new Rectangle(256, 231, 350, 43), 21, white, true);
                Txt(
                    g,
                    !app.happReady ? "Укажите путь к EXE"
                        : app.vpnRunning ? "Приложение запущено"
                        : "Приложение не запущено",
                    new Rectangle(256, 278, 480, 28),
                    15,
                    app.vpnRunning ? mint : muted
                );
                Txt(
                    g,
                    "Сервер и подключение выбираются в самом клиенте.",
                    new Rectangle(256, 311, 510, 30),
                    14,
                    muted
                );
                Button(
                    g,
                    256,
                    371,
                    510,
                    "Открыть " + vpnNames[client],
                    delegate
                    {
                        if (app.happReady)
                            app.Connect(true);
                        else
                            PickFile(true, client);
                    },
                    true
                );
                ClientPicker(g, client);
                return;
            }
            SelectBox(
                g,
                256,
                127,
                245,
                "По нажатию",
                new[] { "Подключить", "Вкл. / выкл.", "Открыть VPN-клиент", "Выбрать сервер" },
                app.vpnMode,
                delegate(int i)
                {
                    app.vpnMode = i;
                    app.SaveExtras();
                }
            );
            SelectBox(
                g,
                521,
                127,
                245,
                "Режим подключения",
                new[] { "Как в клиенте", "Прокси", "TUN" },
                app.tunnel,
                delegate(int i)
                {
                    if (!loading)
                    {
                        app.tunnel = i;
                        app.SaveExtras();
                        vpnNote = "Режим применится при подключении.";
                    }
                }
            );
            Section(g, 217, 279);
            bool ready = catalog != null && catalog.groups.Count > 0;
            var group = ready ? catalog.groups[provider] : null;
            if (ready)
            {
                SelectBox(
                    g,
                    256,
                    226,
                    335,
                    "VPN-сервис   ·   Подписка",
                    new string[catalog.groups.Count],
                    provider,
                    delegate(int n)
                    {
                        if (loading)
                            return;
                        provider = n;
                        server = n == catalog.activeGroup ? catalog.activeServer : 0;
                        vpnNote = "";
                        var selected = catalog.groups[n];
                        if (selected.locations.Count == 0 && selected.heading != null)
                            Scan(selected.heading, false);
                    },
                    delegate(Graphics canvas, int n, Rectangle r)
                    {
                        DrawName(canvas, catalog.groups[n].heading, r, n);
                    }
                );
            }
            else
                Txt(
                    g,
                    app.happReady ? "Подписки VPN" : "Выберите VPN-клиент",
                    new Rectangle(256, 238, 330, 52),
                    16,
                    white,
                    true
                );
            Button(
                g,
                607,
                255,
                159,
                loading ? "Читаем…" : "Обновить",
                delegate
                {
                    if (!app.happReady)
                        PickFile(true);
                    else
                        Scan(null, false);
                }
            );
            if (ready && group.locations.Count != 0)
            {
                SelectBox(
                    g,
                    256,
                    302,
                    510,
                    "Сервер   ·   " + group.locations.Count + "   ·   пинг по данным Happ",
                    new string[group.locations.Count],
                    server,
                    delegate(int n)
                    {
                        if (loading)
                            return;
                        server = n;
                        vpnNote = "Нажмите «Подключить», чтобы применить выбор.";
                    },
                    delegate(Graphics canvas, int n, Rectangle r)
                    {
                        DrawName(canvas, group.locations[n], r, n);
                    },
                    46
                );
            }
            else if (ready)
                Button(
                    g,
                    256,
                    326,
                    510,
                    "Раскрыть подписку",
                    delegate
                    {
                        Scan(group.heading, false);
                    }
                );
            Txt(
                g,
                vpnNote == "" && ready
                    ? "Подписок — " + catalog.groups.Count + "     Серверов — " + catalog.Total
                    : vpnNote,
                new Rectangle(254, 384, 519, 39),
                14,
                muted
            );
            Button(
                g,
                256,
                436,
                247,
                "Отключить",
                delegate
                {
                    if (app.happReady && !loading)
                        HappCommand(app.happ, "happ://disconnect");
                }
            );
            Button(
                g,
                519,
                436,
                247,
                "Подключить",
                delegate
                {
                    if (loading)
                        return;
                    if (!ready || group.locations.Count == 0)
                    {
                        if (!app.happReady)
                            PickFile(true);
                        else
                            Scan(ready ? group.heading : null, false);
                        return;
                    }
                    Scan(group.locations[server], true);
                },
                true
            );
            ClientPicker(g, client);
        }

        void ClientPicker(Graphics g, int client)
        {
            Section(g, 507, 94);
            if (client == 0)
                Button(
                    g,
                    570,
                    514,
                    197,
                    loading ? "Подождите…" : "Проверить пинг",
                    delegate
                    {
                        if (!loading && !app.vpnBusy)
                            Scan(null, false, false, true);
                    },
                    false,
                    27
                );
            SelectBox(
                g,
                256,
                516,
                255,
                "VPN-клиент",
                vpnNames,
                client,
                delegate(int i)
                {
                    if (loading || app.vpnBusy || i == client)
                        return;
                    string file = KnownVpn(i);
                    if (file == null)
                        PickFile(true, i);
                    else
                        SetClient(file);
                }
            );
            Button(
                g,
                525,
                545,
                119,
                "Открыть",
                delegate
                {
                    if (!app.happReady)
                        PickFile(true);
                    else if (client == 0)
                        HappCommand(app.happ, "happ://open");
                    else
                        app.Connect(true);
                }
            );
            Button(
                g,
                651,
                545,
                116,
                "Путь",
                delegate
                {
                    if (!loading && !app.vpnBusy)
                        PickFile(true);
                }
            );
        }

        void FolderPage(Graphics g)
        {
            Section(g, 83, 167);
            int size = 32 * app.folderScale / 100;
            Fill(g, new Rectangle(271, 104, 484, 124), 23, surfaces[app.folderTheme]);
            var ink = accents[app.folderColor];
            using (var outline = Round(new Rectangle(271, 104, 484, 124), 46))
            using (var pen = new Pen(Color.FromArgb(100, ink)))
                g.DrawPath(pen, outline);
            string[] names = { "Документы", "Музыка", "Фото", "Видео" };
            for (int i = 0; i < 4; i++)
            {
                int x = 333 + 120 * i;
                int j = i;
                var tile = new Rectangle(x - 53, 112, 106, 108);
                if (tile.Contains(pointer))
                    Fill(g, tile, 14, Color.FromArgb(32, ink));
                MediaArt(g, x, 152, size, ink, i);
                Hit(
                    tile,
                    delegate
                    {
                        var folders = new[]
                        {
                            Environment.SpecialFolder.MyDocuments,
                            Environment.SpecialFolder.MyMusic,
                            Environment.SpecialFolder.MyPictures,
                            Environment.SpecialFolder.MyVideos,
                        };
                        var path = Environment.GetFolderPath(folders[j]);
                        if (!Directory.Exists(path))
                        {
                            MessageBox.Show(this, "Папка недоступна.", "All in Windows");
                            return;
                        }
#if !WINTOOL_TEST
                        try
                        {
                            using (
                                System.Diagnostics.Process.Start(
                                    new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }
                                )
                            ) { }
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(this, ex.Message, "All in Windows");
                        }
#endif
                    }
                );
                Txt(g, names[i], new Rectangle(x - 56, 186, 112, 29), 13, white, false, 1);
            }
            Section(g, 262, 102);
            Toggle(
                g,
                248,
                269,
                530,
                "Папки рабочего стола в островках",
                app.folderMode,
                delegate
                {
                    app.SetFolderMode(!app.folderMode);
                }
            );
            Txt(
                g,
                "Дважды нажмите на папку, чтобы открыть сетку файлов и ярлыков.",
                new Rectangle(255, 315, 520, 30),
                14,
                muted
            );
            Section(g, 376, 225);
            Palette(
                g,
                256,
                393,
                161,
                app.folderTheme,
                delegate(int i)
                {
                    app.folderTheme = i;
                    app.SaveExtras();
                }
            );
            Palette(g, 429, 393, 158, app.folderColor, app.ChooseFolderColor, true, "Цвет папок");
            SelectBox(
                g,
                600,
                393,
                166,
                "Столбцы",
                new[] { "3", "4", "5", "6" },
                app.cols - 3,
                delegate(int i)
                {
                    app.cols = i + 3;
                    app.SaveExtras();
                }
            );
            ScaleRow(
                g,
                480,
                "Размер значков",
                app.folderScale,
                delegate(int n)
                {
                    app.folderScale = n;
                    app.SaveExtras();
                }
            );
            Txt(g, "Размер значков", new Rectangle(256, 546, 325, 35), 14, muted);
            Txt(g, size + " px", new Rectangle(610, 546, 154, 35), 14, white, true, 2);
        }

        void PickFile(bool vpn, int expected = -1)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = vpn
                    ? (
                        expected < 0
                            ? "Выберите Happ, v2rayN, Hiddify или Incy"
                            : "Укажите EXE для " + vpnNames[expected]
                    )
                    : "Выберите стратегию в папке Flowseal";
                dlg.Filter = vpn ? "Приложения Windows|*.exe" : "Стратегии Flowseal|general*.bat";
                dlg.RestoreDirectory = true;
                var dir = Path.GetDirectoryName(vpn ? app.happ : app.zap);
                if (Directory.Exists(dir))
                    dlg.InitialDirectory = dir;
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                if (!ValidFile(dlg.FileName, vpn) || (expected >= 0 && ClientId(dlg.FileName) != expected))
                {
                    MessageBox.Show(
                        this,
                        vpn
                            ? "Выберите исполняемый файл поддерживаемого VPN-клиента."
                            : "Выберите general*.bat рядом с service.bat и папкой bin.",
                        NameApp
                    );
                    return;
                }
                if (vpn)
                {
                    SetClient(dlg.FileName);
                    return;
                }
                else
                {
                    app.zap = dlg.FileName;
                    flowNote = "";
                    app.testStatus = "";
                }
                app.SaveExtras();
                LoadPage();
            }
        }
    }
}
