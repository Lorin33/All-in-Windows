using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class Island
{
    sealed partial class Home
    {
        const string WindowsTitle = "All in Windows · WinTool",
            GameTitle = "All in Windows · GameTool";
        readonly Rectangle brand = new Rectangle(13, 11, 181, 64);
        readonly Timer modeTimer = new Timer { Interval = 15 };
        readonly Stopwatch modeClock = new Stopwatch();
        Bitmap windowsFrame,
            gameFrame;
        bool inGame;
        double phase;
        bool gamesSelected;

        void InitMode()
        {
            modeTimer.Tick += delegate
            {
                double step = modeClock.Elapsed.TotalMilliseconds / 540;
                modeClock.Restart();
                phase += inGame ? step : -step;
                if (phase <= 0 || phase >= 1)
                    FinishMode(inGame);
                else
                    Invalidate();
            };
        }

        void FreeFrames()
        {
            if (windowsFrame != null)
            {
                windowsFrame.Dispose();
                windowsFrame = null;
            }
            if (gameFrame != null)
            {
                gameFrame.Dispose();
                gameFrame = null;
            }
        }

        void DisposeMode()
        {
            modeTimer.Dispose();
            FreeFrames();
        }

        void FinishMode(bool game)
        {
            modeTimer.Stop();
            modeClock.Reset();
            FreeFrames();
            inGame = game;
            phase = game ? 1 : 0;
            Text = game ? GameTitle : WindowsTitle;
            hits.Clear();
            SyncTimers();
            Invalidate();
        }

        void ToggleMode()
        {
            // Reverse the running wipe without taking another snapshot.
            if (modeTimer.Enabled)
            {
                inGame = !inGame;
                return;
            }
            popup = null;
            Capture = false;
            slide = null;
            dragging = scrollDrag = false;
            motion.Stop();
            dy = 0;
            nav = tab;
            fade = 1;
            if (previous != null)
            {
                previous.Dispose();
                previous = null;
            }
            if (reduced)
            {
                FinishMode(!inGame);
                return;
            }
            windowsFrame = new Bitmap(vw + extraX, vh + extraY);
            using (var g = Graphics.FromImage(windowsFrame))
            using (var pe = new PaintEventArgs(g, ClientRectangle))
                PaintWindows(pe);
            gameFrame = new Bitmap(vw + extraX, vh + extraY);
            using (var g = Graphics.FromImage(gameFrame))
                PaintGame(g);
            hits.Clear();
            Hit(brand, ToggleMode);
            inGame = !inGame;
            modeTimer.Interval = quiet ? 30 : 15;
            modeClock.Restart();
            modeTimer.Start();
            SyncTimers();
            Invalidate();
        }

        const int vw = 826,
            vh = 622;
        bool full;
        Rectangle normal;
        float Zoom
        {
            get
            {
                return Math.Max(.1f, Math.Min(ClientSize.Width / (float)vw, ClientSize.Height / (float)vh));
            }
        }
        int extraX
        {
            get { return Math.Max(0, (int)Math.Round(ClientSize.Width / Zoom) - vw); }
        }
        int extraY
        {
            get { return Math.Max(0, (int)Math.Round(ClientSize.Height / Zoom) - vh); }
        }

        // The sidebar and title bar stay pinned. Only the body is centred.
        Point Logical(Point p)
        {
            int x = (int)Math.Floor(p.X / Zoom),
                y = (int)Math.Floor(p.Y / Zoom);
            if (x < 204 || y < 73)
                return new Point(x, y);
            x -= extraX / 2;
            y -= extraY / 2;
            if (x < 204 || y < 73)
                return new Point(-1, vh + 1);
            return new Point(x, y);
        }

        void FitWindow()
        {
            if (WindowState == FormWindowState.Minimized)
                return;
            if (modeTimer.Enabled)
                FinishMode(inGame);
            using (var path = Round(ClientRectangle, 38))
                Region = full ? null : new Region(path);
            hits.Clear();
            Invalidate();
        }

        void Expand(bool screen)
        {
            if (full && screen && Bounds != Screen.FromControl(this).Bounds)
                Bounds = Screen.FromControl(this).Bounds;
            else if (full)
            {
                full = false;
                Bounds = normal;
            }
            else
            {
                normal = Bounds;
                var s = Screen.FromControl(this);
                full = true;
                Bounds = screen ? s.Bounds : s.WorkingArea;
            }
            FitWindow();
        }

        int Edge(Point p)
        {
            if (full)
                return 0;
            int x =
                p.X < 8 ? 1
                : p.X >= Width - 8 ? 2
                : 0;
            return p.Y < 8 ? 3 + x
                : p.Y >= Height - 8 ? 6 + x
                : x;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr wp, IntPtr lp);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var state = g.Save();
            if (
                !modeTimer.Enabled
                && !inGame
                && !HideAd
                && navExtra == extraY
                && e.ClipRectangle == BannerPixels()
            )
            {
                g.ScaleTransform(Zoom, Zoom);
                PaintBanner(g);
                g.Restore(state);
                return;
            }
            g.ScaleTransform(Zoom, Zoom);
            var clip = e.ClipRectangle;
            if (Zoom != 1 || extraX != 0 || extraY != 0)
                clip = new Rectangle(0, 0, vw, vh);
            using (var pe = new PaintEventArgs(g, clip))
                PaintMode(pe);
            if (!modeTimer.Enabled && (inGame || !new Rectangle(14, 427 + navExtra, 176, 99).Contains(clip)))
                WindowButtons(g);
            g.Restore(state);
        }

        void PaintMode(PaintEventArgs e)
        {
            var g = e.Graphics;
            double t = phase * phase * (3 - 2 * phase);
            if (modeTimer.Enabled)
            {
                g.Clear(inGame ? C(0x110e14) : bg);
                // Only composite the two cached views while the blade crosses the window.
                int w = windowsFrame.Width,
                    h = windowsFrame.Height;
                g.DrawImage(windowsFrame, 0, 0, w, h);
                int x = (int)((w + 310) * t) - 50;
                var state = g.Save();
                using (var clip = new GraphicsPath())
                {
                    clip.AddPolygon(
                        new[]
                        {
                            new Point(-300, 0),
                            new Point(x, 0),
                            new Point(x - 210, h),
                            new Point(-300, h),
                        }
                    );
                    g.SetClip(clip, CombineMode.Intersect);
                    g.DrawImage(gameFrame, 0, 0, w, h);
                }
                g.Restore(state);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                state = g.Save();
                g.TranslateTransform(x, 0);
                g.RotateTransform((float)(Math.Atan2(210, h) * 180 / Math.PI));
                using (
                    var glow = new LinearGradientBrush(
                        new Rectangle(-105, -1, 106, h + 60),
                        Color.Transparent,
                        Color.FromArgb(110, 237, 20, 61),
                        0f
                    )
                )
                    g.FillRectangle(glow, -104, 0, 104, h + 50);
                using (var edge = new Pen(C(0xff8895), 2))
                    g.DrawLine(edge, 0, 0, 0, h + 50);
                g.Restore(state);
            }
            else if (inGame)
                PaintGame(g);
            else
                PaintWindows(e);
            if (e.ClipRectangle.IntersectsWith(brand))
            {
                PaintAvatar(g, t);
                PaintSwitch(g, t);
            }
        }

        void PaintSwitch(Graphics g, double t)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(169, 42);
            g.RotateTransform((float)(180 * t));
            Color accent = Color.FromArgb(86 + (int)(169 * t), 227 - (int)(77 * t), 202 - (int)(33 * t));
            if (brand.Contains(pointer))
                Fill(g, new Rectangle(-19, -19, 38, 38), 19, Color.FromArgb(32, accent));
            using (var stroke = new Pen(accent, 2.6f))
            using (var brush = new SolidBrush(accent))
            {
                stroke.StartCap = LineCap.Round;
                for (int i = 0; i < 2; i++)
                {
                    g.DrawArc(stroke, -10, -10, 20, 20, 195, 135);
                    var tip = g.Save();
                    g.RotateTransform(-30);
                    g.FillPolygon(
                        brush,
                        new PointF[] { new PointF(5.5f, -1), new PointF(14.5f, -1), new PointF(10, 5) }
                    );
                    g.Restore(tip);
                    g.RotateTransform(180);
                }
            }
            g.Restore(state);
        }

        void PaintBrand(Graphics g, bool game)
        {
            if (brand.Contains(pointer))
                Fill(g, brand, 15, game ? C(0x371921) : C(0x242b37));
            Txt(g, "AIW", new Rectangle(66, 14, 132, 34), 24, white, true);
            Txt(
                g,
                game ? "GameTool" : "WinTool",
                new Rectangle(67, 44, 132, 22),
                14,
                game ? C(0xff96a9) : mint
            );
            Hit(brand, ToggleMode);
        }

        void PaintAvatar(Graphics g, double t)
        {
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var tone = Color.FromArgb(40 + (int)(158 * t), 45 - (int)(21 * t), 56 + (int)(10 * t));
            Fill(g, new Rectangle(20, 21, 42, 42), 12, tone);
            using (var p = new Pen(Color.FromArgb(68, Color.White)))
            using (var path = Round(new Rectangle(20, 21, 42, 42), 24))
                g.DrawPath(p, path);
            g.TranslateTransform(41, 42);
            g.RotateTransform((float)(180 * t - (t >= .5 ? 180 : 0)));
            float scale = (float)(1 + .16 * Math.Sin(Math.PI * t));
            float fold = (float)Math.Min(1, Math.Abs(2 * t - 1) * 2.8);
            g.ScaleTransform(scale * Math.Max(.025f, fold), scale);
            if (t < .5)
                DrawHammer(g, 0, 0, 27, Color.White);
            else
            {
                g.RotateTransform(42);
                g.FillPolygon(
                    Brushes.White,
                    new[]
                    {
                        new Point(0, -18),
                        new Point(3, -12),
                        new Point(3, 5),
                        new Point(-3, 5),
                        new Point(-3, -12),
                    }
                );
                Fill(g, new Rectangle(-9, 4, 18, 3), 1, white);
                g.FillRectangle(Brushes.White, -1.5f, 6, 3, 8);
                g.FillEllipse(Brushes.White, -3, 12, 6, 5);
            }
            g.Restore(st);
        }

        static readonly string[] supportedGames = new string[0];
        static readonly Color rose = C(0xff829b),
            dust = C(0xb9a6b0);

        void IslandButton(Graphics g, bool games)
        {
            var box = new Rectangle(games ? 522 : 232, 94, 276, 98);
            bool active = gamesSelected == games;
            Color accent = active ? rose : dust;
            Fill(
                g,
                box,
                20,
                active ? C(0x482033)
                    : box.Contains(pointer) ? C(0x362431)
                    : C(0x241c26)
            );
            Fill(g, new Rectangle(box.X + 18, 120, 46, 46), 14, active ? C(0x70263e) : C(0x392c39));
            Txt(
                g,
                games ? "\uE7FC" : "\uE90F",
                new Rectangle(box.X + 18, 120, 46, 46),
                23,
                accent,
                false,
                1,
                "Segoe MDL2 Assets"
            );
            Txt(g, games ? "Игры" : "Утилиты", new Rectangle(box.X + 79, 110, 161, 35), 20, white, true);
            Txt(
                g,
                games ? "Поддержка игр" : "Инструменты Windows",
                new Rectangle(box.X + 79, 143, 190, 25),
                13,
                accent
            );
            if (active)
                Fill(g, new Rectangle(box.X + 111, 186, 54, 3), 1, rose);
            Hit(
                box,
                delegate
                {
                    gamesSelected = games;
                }
            );
        }

        void GameTools(Graphics g)
        {
            var hub = app.toolsHub;
            for (int i = 0; i < 4; i++)
            {
                int n = i,
                    y = 220 + 89 * i;
                var row = new Rectangle(232, y, 566, 78);
                bool on = i < 3 && hub.windows[i].Visible;
                Fill(g, row, 16, row.Contains(pointer) ? C(0x32232e) : C(0x211922));
                UtilityIcon(g, i, 268, y + 39, rose);
                Txt(g, ToolsHub.labels[i], new Rectangle(301, y + 11, 345, 29), 16, white, true);
                Txt(g, ToolsHub.hints[i], new Rectangle(301, y + 40, 355, 25), 13, dust);
                var button = new Rectangle(666, y + 20, 114, 38);
                Fill(g, button, 13, on ? C(0x502238) : C(0x372936));
                Txt(
                    g,
                    i == 3 ? "Выделить"
                        : on ? "Скрыть"
                        : "Показать",
                    button,
                    14,
                    rose,
                    true,
                    1
                );
                Hit(
                    row,
                    delegate
                    {
                        hub.Run(n);
                    }
                );
            }
        }

        void GameList(Graphics g)
        {
            Txt(g, "Поддерживаемые игры", new Rectangle(232, 214, 566, 40), 19, white, true);
            if (supportedGames.Length == 0)
            {
                Fill(g, new Rectangle(232, 269, 566, 238), 18, C(0x211922));
                Txt(g, "\uE7FC", new Rectangle(232, 306, 566, 58), 40, rose, false, 1, "Segoe MDL2 Assets");
                Txt(g, "Список пока пуст", new Rectangle(232, 369, 566, 35), 19, white, true, 1);
                Txt(
                    g,
                    "Здесь появятся игры, для которых выйдут функции GameTool.",
                    new Rectangle(232, 409, 566, 28),
                    14,
                    dust,
                    false,
                    1
                );
                return;
            }
            for (int i = 0; i < supportedGames.Length; i++)
                Txt(g, supportedGames[i], new Rectangle(232, 264 + i * 46, 566, 44), 16, white, true);
        }

        void PaintGame(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(C(0x110e14));
            hits.Clear();
            using (
                var bgBrush = new LinearGradientBrush(
                    new Rectangle(0, 0, 204, vh + extraY),
                    C(0x24141e),
                    C(0x181119),
                    90f
                )
            )
                g.FillRectangle(bgBrush, 0, 0, 204, vh + extraY);
            PaintBrand(g, true);
            BladeArt(g);
            var back = new Rectangle(15, 527, 174, 44);
            Fill(g, back, 12, back.Contains(pointer) ? C(0x49202e) : C(0x2b1c25));
            DrawHammer(g, 39, 549, 19, white);
            Txt(g, "В WinTool", new Rectangle(59, 527, 88, 44), 15, white, true);
            Txt(g, "Esc", new Rectangle(148, 527, 40, 44), 12, dust);
            Hit(back, ToggleMode);
            Txt(g, "GameTool   /   " + RunningVersion.ToString(3), new Rectangle(21, 578, 170, 26), 13, dust);
            Txt(g, "GameTool", new Rectangle(232, 19, 340, 50), 28, white, true);
            var content = g.Save();
            g.TranslateTransform(extraX / 2, extraY / 2);
            IslandButton(g, false);
            IslandButton(g, true);
            if (gamesSelected)
                GameList(g);
            else
                GameTools(g);
            g.Restore(content);
        }

        static void BladeArt(Graphics g)
        {
            var st = g.Save();
            g.TranslateTransform(102, 404);
            for (int i = 90; i >= 10; i -= 5)
            {
                using (var brush = new SolidBrush(Color.FromArgb(9, 229, 10, 49)))
                    g.FillEllipse(brush, -i, -i, i * 2, i * 2);
            }
            using (var fine = new Pen(C(0x812039)))
            {
                g.DrawEllipse(fine, -61, -61, 122, 122);
                g.DrawPolygon(
                    fine,
                    new[] { new Point(0, -85), new Point(76, 0), new Point(0, 85), new Point(-76, 0) }
                );
                var rng = new Random(462);
                for (int i = 0; i < 53; i++)
                {
                    int x = rng.Next(-86, 86),
                        y = rng.Next(-90, 108);
                    if (Math.Abs(x) > 14)
                        g.DrawLine(fine, x, y, x + 1, y - 2);
                }
            }
            // Faceted blade, guard and pommel.
            for (int i = 0; i < 2; i++)
            {
                using (
                    var steel = new LinearGradientBrush(
                        new Rectangle(-10, -48, 20, 150),
                        i == 0 ? C(0xffc7c4) : C(0xed4363),
                        C(0xaa082c),
                        90f
                    )
                )
                {
                    g.FillPolygon(
                        steel,
                        new[] { new Point(0, -37), new Point(12, -36), new Point(8, 68), new Point(0, 96) }
                    );
                    g.FillPolygon(
                        steel,
                        new[]
                        {
                            new Point(0, -33),
                            new Point(32, -40),
                            new Point(40, -51),
                            new Point(38, -33),
                            new Point(0, -21),
                        }
                    );
                    g.FillPolygon(
                        steel,
                        new[]
                        {
                            new Point(0, -88),
                            new Point(7, -79),
                            new Point(4, -74),
                            new Point(4, -35),
                            new Point(0, -31),
                        }
                    );
                }
                g.ScaleTransform(-1, 1);
            }
            g.FillPolygon(
                Brushes.Crimson,
                new[] { new Point(0, -44), new Point(7, -34), new Point(0, -24), new Point(-7, -34) }
            );
            g.Restore(st);
        }
    }
}
