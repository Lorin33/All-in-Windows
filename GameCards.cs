using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class Island
{
    sealed partial class Home
    {
        // Demo state belongs to this window only. No clients or game files are queried.
        readonly GameCard[] cards =
        {
            new GameCard("Escape from Tarkov", "Tarkov", "Рейды", 0x222722, 0x92815a, 0xf0cd91),
            new GameCard("STALCRAFT", "Stalcraft", "Вылазки", 0x2d1f20, 0xb64c29, 0xff9a62),
            new GameCard("Genshin Impact", "Genshin", "Забеги", 0x1e2240, 0x5577bb, 0xbce7ff),
        };
        int openCard = -1;
        readonly Timer demoPulse = new Timer { Interval = 500 };

        sealed class GameCard : IDisposable
        {
            public readonly string Name,
                CounterLabel;
            public readonly Color Base,
                Sky,
                Accent;
            public readonly Stopwatch Clock = new Stopwatch();
            public int Count;
            readonly string resource;
            Bitmap background;

            public GameCard(string name, string icon, string label, int start, int end, int highlight)
            {
                Name = name;
                resource = icon;
                CounterLabel = label;
                Base = C(start);
                Sky = C(end);
                Accent = C(highlight);
            }

            public void Dispose()
            {
                if (background != null)
                    background.Dispose();
                if (icon != null)
                    icon.Dispose();
            }

            // Cache the small landscapes at double resolution for high-DPI windows.
            public Bitmap Art()
            {
                if (background != null)
                    return background;
                var image = new Bitmap(1132, 216);
                using (var g = Graphics.FromImage(image))
                {
                    g.ScaleTransform(2, 2);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var bounds = new Rectangle(0, 0, 566, 108);
                    using (var brush = new LinearGradientBrush(bounds, Base, Sky, 8f))
                        g.FillRectangle(brush, bounds);
                    using (var light = new SolidBrush(Color.FromArgb(135, Accent)))
                        g.FillEllipse(
                            light,
                            resource == "Genshin" ? 412 : 401,
                            15,
                            resource == "Genshin" ? 28 : 48,
                            resource == "Genshin" ? 28 : 48
                        );
                    if (resource == "Genshin")
                        Mountains(g);
                    else
                        Industrial(g, resource == "Stalcraft");
                    using (
                        var fade = new LinearGradientBrush(
                            new Rectangle(0, 0, 566, 108),
                            Base,
                            Color.FromArgb(0, Base),
                            0f
                        )
                    )
                    {
                        fade.InterpolationColors = new ColorBlend
                        {
                            Positions = new[] { 0f, .49f, .74f, 1f },
                            Colors = new[]
                            {
                                Base,
                                Color.FromArgb(245, Base),
                                Color.FromArgb(0, Base),
                                Color.FromArgb(0, Base),
                            },
                        };
                        g.FillRectangle(fade, bounds);
                    }
                }
                background = image;
                return image;
            }

            public void Avatar(Graphics g, Rectangle box)
            {
                if (icon == null)
                {
                    using (
                        var stream = typeof(Island).Assembly.GetManifestResourceStream("WinTool." + resource)
                    )
                    using (var source = Image.FromStream(stream))
                        icon = new Bitmap(source);
                }
                Fill(g, box, 13, C(0x16171b));
                var state = g.Save();
                using (var clip = Round(box, 26))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(icon, box);
                    g.Restore(state);
                    using (var p = new Pen(Color.FromArgb(88, Accent), 1))
                        g.DrawPath(p, clip);
                }
            }

            Bitmap icon;

            void Industrial(Graphics g, bool zone)
            {
                var rng = new Random(87);
                using (var far = new SolidBrush(Color.FromArgb(128, Base)))
                using (var dark = new SolidBrush(Base))
                using (var pen = new Pen(Base, 1.4f))
                {
                    for (int x = 245; x < 566; x += 13)
                    {
                        int top = rng.Next(53, 83);
                        g.FillRectangle(far, x, top, 15, 108 - top);
                        g.FillRectangle(far, x + 3, top - rng.Next(2, 13), 2, 18);
                    }
                    if (zone)
                    {
                        // Ferris wheel, spokes and suspended cabins.
                        g.DrawLine(pen, 446, 50, 428, 98);
                        g.DrawLine(pen, 446, 50, 464, 98);
                        g.DrawEllipse(pen, 410, 14, 72, 72);
                        g.DrawEllipse(pen, 414, 18, 64, 64);
                        for (int i = 0; i < 16; i++)
                        {
                            double a = i * Math.PI / 8;
                            float x = 446 + (float)Math.Cos(a) * 36,
                                y = 50 + (float)Math.Sin(a) * 36;
                            g.DrawLine(pen, 446, 50, x, y);
                            g.FillRectangle(dark, x - 3, y, 6, 5);
                        }
                        g.FillRectangle(dark, 343, 37, 8, 56);
                        g.FillRectangle(dark, 359, 51, 6, 41);
                        g.FillRectangle(dark, 322, 70, 62, 38);
                    }
                    else
                    {
                        // Lattice transmission tower and cables.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            g.DrawLine(pen, 455, 9, 455 + side * 14, 94);
                            for (int i = 0; i < 3; i++)
                            {
                                int y = 23 + 16 * i,
                                    w = 15 + i * 4;
                                g.DrawLine(pen, 455, y - 8, 455 + side * w, y);
                                g.DrawLine(pen, 455, y, 455 + side * w, y);
                                g.DrawBezier(
                                    pen,
                                    455 + side * w,
                                    y,
                                    455 + side * 65,
                                    y + 21,
                                    455 + side * 100,
                                    y + 22,
                                    455 + side * 181,
                                    y - 8
                                );
                            }
                            g.DrawLine(pen, 455 + side * 6, 39, 455 - side * 10, 66);
                            g.DrawLine(pen, 455 + side * 10, 66, 455 - side * 14, 91);
                        }
                    }
                    g.FillRectangle(dark, 260, 92, 306, 16);
                    for (int x = 262; x < 578; x += rng.Next(5, 11))
                    {
                        int h = rng.Next(14, 39) + (x > 484 ? 23 : 0);
                        for (int level = 0; level < 3; level++)
                        {
                            int w = 4 + level * 3,
                                y = 99 - h + level * h / 5;
                            g.FillPolygon(
                                dark,
                                new[]
                                {
                                    new Point(x, y),
                                    new Point(x - w, y + h / 2),
                                    new Point(x + w, y + h / 2),
                                }
                            );
                        }
                        g.FillRectangle(dark, x - 2, 91, 4, 9);
                    }
                }
            }

            void Mountains(Graphics g)
            {
                var rng = new Random(102);
                using (var stars = new SolidBrush(Color.FromArgb(235, 255, 243, 210)))
                {
                    for (int i = 0; i < 38; i++)
                    {
                        int x = rng.Next(285, 562),
                            y = rng.Next(5, 65),
                            s = i % 6 == 0 ? 4 : 1;
                        g.FillPolygon(
                            stars,
                            new[]
                            {
                                new Point(x, y - s * 2),
                                new Point(x + 1, y - 1),
                                new Point(x + s, y),
                                new Point(x + 1, y + 1),
                                new Point(x, y + s * 2),
                                new Point(x - 1, y + 1),
                                new Point(x - s, y),
                                new Point(x - 1, y - 1),
                            }
                        );
                    }
                }
                for (int layer = 0; layer < 3; layer++)
                {
                    using (var brush = new SolidBrush(Color.FromArgb(100 + layer * 70, Base)))
                    {
                        for (int x = 236; x < 600; x += 32)
                        {
                            int top = rng.Next(32, 66) + layer * 17;
                            g.FillPolygon(
                                brush,
                                new[]
                                {
                                    new Point(x - 47, 108),
                                    new Point(x - 7, top + 9),
                                    new Point(x, top),
                                    new Point(x + 12, top + 18),
                                    new Point(x + 20, top + 20),
                                    new Point(x + 57, 108),
                                }
                            );
                        }
                    }
                }
                using (var brush = new SolidBrush(Base))
                {
                    for (int n = 0; n < 3; n++)
                    {
                        int x = 463 + n * 11,
                            y = n == 1 ? 21 : 40;
                        g.FillRectangle(brush, x - 4, y + 17, 8, 50);
                        g.FillPolygon(
                            brush,
                            new[] { new Point(x - 7, y + 20), new Point(x, y), new Point(x + 7, y + 20) }
                        );
                    }
                }
            }
        }

        void GameList(Graphics g)
        {
            int y = 214;
            int height = openCard < 0 ? 108 : 88;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                int index = i;
                bool expanded = openCard == i;
                var box = new Rectangle(232, y, 566, height);
                int cy = y + height / 2;
                if (expanded)
                    Fill(g, new Rectangle(box.X, y, 566, height + 94), 18, card.Base);
                using (var path = Round(box, 36))
                using (var sky = new TextureBrush(card.Art(), WrapMode.TileFlipXY))
                {
                    var previousMode = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sky.TranslateTransform(box.Left, box.Top);
                    sky.ScaleTransform(.5f, height / 216f);
                    g.FillPath(sky, path);
                    g.InterpolationMode = previousMode;
                    if (box.Contains(pointer))
                        using (var hover = new SolidBrush(Color.FromArgb(16, Color.White)))
                            g.FillPath(hover, path);
                }
                card.Avatar(g, new Rectangle(249, cy - 31, 62, 62));
                Txt(g, card.Name, new Rectangle(329, cy - 29, 285, 34), 21, white, true);
                Txt(
                    g,
                    expanded ? "Скрыть программы" : "Показать программы",
                    new Rectangle(330, cy + 5, 242, 24),
                    14,
                    card.Accent
                );
                Fill(g, new Rectangle(740, cy - 19, 38, 38), 19, Color.FromArgb(185, card.Base));
                using (var p = new Pen(white, 2))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    int sign = expanded ? -1 : 1;
                    g.DrawLines(
                        p,
                        new[]
                        {
                            new Point(753, cy - 3 * sign),
                            new Point(759, cy + 3 * sign),
                            new Point(765, cy - 3 * sign),
                        }
                    );
                }
                Hit(
                    box,
                    delegate
                    {
                        openCard = openCard == index ? -1 : index;
                        SyncTimers();
                    }
                );
                if (index == 0 && expanded)
                {
                    var mapButton = new Rectangle(644, y + height + 34, 136, 36);
                    Fill(g, mapButton, 10, mapButton.Contains(pointer) ? C(0xffdb94) : card.Accent);
                    Txt(
                        g,
                        "\uE909",
                        new Rectangle(mapButton.X + 6, mapButton.Y, 33, 36),
                        17,
                        card.Base,
                        false,
                        1,
                        "Segoe MDL2 Assets"
                    );
                    Txt(
                        g,
                        "Мини-карта",
                        new Rectangle(mapButton.X + 39, mapButton.Y, 97, 36),
                        15,
                        card.Base,
                        true
                    );
                    Hit(mapButton, app.OpenRaidMap);
                }
                y += height;
                if (expanded)
                {
                    DrawPrograms(g, card, y);
                    y += 94;
                }
                y += 12;
            }
        }

        void DemoButton(Graphics g, int x, int y, int width, string label, Color accent, Action action)
        {
            var box = new Rectangle(x, y, width, 32);
            bool hover = box.Contains(pointer);
            Fill(g, box, 10, Color.FromArgb(hover ? 68 : 32, accent));
            Txt(g, label, box, width > 40 ? 13 : 18, accent, true, 1);
            Hit(box, action);
        }

        void DrawPrograms(Graphics g, GameCard card, int y)
        {
            bool eft = card == cards[0];
            var elapsed = card.Clock.Elapsed;
            string time = string.Format(
                "{0:00}:{1:00}:{2:00}",
                (int)elapsed.TotalHours,
                elapsed.Minutes,
                elapsed.Seconds
            );
            Txt(g, "Секундомер", new Rectangle(252, y + 6, 172, 26), 13, card.Accent, true);
            Txt(
                g,
                time,
                new Rectangle(252, y + 36, eft ? 91 : 109, 33),
                eft ? 17 : 20,
                white,
                true,
                0,
                "Consolas"
            );
            DemoButton(
                g,
                eft ? 344 : 364,
                y + 36,
                eft ? 62 : 78,
                card.Clock.IsRunning ? "Пауза" : "Старт",
                card.Accent,
                delegate
                {
                    if (card.Clock.IsRunning)
                        card.Clock.Stop();
                    else
                        card.Clock.Start();
                    SyncTimers();
                }
            );
            DemoButton(
                g,
                eft ? 411 : 448,
                y + 36,
                eft ? 62 : 76,
                "Сброс",
                card.Accent,
                delegate
                {
                    card.Clock.Reset();
                    SyncTimers();
                }
            );
            Fill(g, new Rectangle(eft ? 482 : 545, y + 15, 1, 59), 0, Color.FromArgb(42, white));
            Txt(g, card.CounterLabel, new Rectangle(eft ? 495 : 569, y + 6, 124, 26), 13, card.Accent, true);
            DemoButton(
                g,
                eft ? 495 : 569,
                y + 36,
                eft ? 34 : 38,
                "−",
                card.Accent,
                delegate
                {
                    if (card.Count > 0)
                        card.Count--;
                }
            );
            Txt(
                g,
                card.Count.ToString(),
                new Rectangle(eft ? 530 : 609, y + 36, eft ? 60 : 74, 32),
                eft ? 15 : 19,
                white,
                true,
                1
            );
            DemoButton(
                g,
                eft ? 591 : 685,
                y + 36,
                eft ? 34 : 38,
                "+",
                card.Accent,
                delegate
                {
                    if (card.Count < 99999)
                        card.Count++;
                }
            );
            if (eft)
                return;
            Fill(g, new Rectangle(724, y + 9, 56, 22), 8, Color.FromArgb(35, card.Accent));
            Txt(g, "ДЕМО", new Rectangle(724, y + 9, 56, 22), 11, card.Accent, true, 1);
        }
    }
}
