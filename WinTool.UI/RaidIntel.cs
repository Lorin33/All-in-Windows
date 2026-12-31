using System;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class Island
{
    sealed partial class RaidMap
    {
        // Reference data only: https://json.tarkov.dev/regular/maps (customs).
        // Fees are base rates. Seasonal variants are noted in the detail cards.
        const int BossGroup = 5;

        enum Fare
        {
            All,
            Free,
            Paid,
            Item,
            Coop,
        }

        enum Glyph
        {
            Exit,
            Crate,
            Aid,
            Key,
            Pin,
            Skull,
            Coin,
            Note,
            Pair,
            Flare,
            Start,
            Layers,
            Star,
            Card,
        }

        static readonly string[] fares = { "Все", "Бесплатно", "Платно", "Предмет", "Вместе" };
        static readonly Glyph[] fareGlyph = { Glyph.Layers, Glyph.Exit, Glyph.Coin, Glyph.Note, Glyph.Pair };
        static readonly Color[] fareInk = { C(0xe4e7df), C(0x81edb4), C(0xffc356), C(0x82cdff), C(0xe5a9ff) };
        static readonly Color bossInk = C(0xff8054);
        Fare fare;
        bool showBosses;

        sealed class Guide
        {
            public readonly Fare Kind;
            public readonly Glyph? Icon;
            public readonly string First,
                Second;

            public Guide(Fare kind, string first, string second, Glyph? icon = null)
            {
                Kind = kind;
                Icon = icon;
                First = first;
                Second = second;
            }
        }

        static Spot Exit(
            int x,
            int z,
            string name,
            string first,
            string second,
            Side side = Side.Both,
            Fare kind = Fare.Free,
            int floor = 0,
            Glyph? icon = null
        )
        {
            var p = Project(x, z);
            return new Spot(p.X, p.Y, 0, name, side, 1, floor, new Guide(kind, first, second, icon));
        }

        static Spot Zone(int x, int z, string name, string first, string second)
        {
            var p = Project(x, z);
            return new Spot(p.X, p.Y, BossGroup, name, Side.Both, 1, 0, new Guide(Fare.All, first, second));
        }

        static readonly Spot[] zones =
        {
            Zone(
                183,
                167,
                "Общежития",
                "Решала со свитой может появиться в районе общежитий.",
                "В сезоне 2 для Решалы указаны только АЗС и Крепость."
            ),
            Zone(
                430,
                56,
                "Новая АЗС",
                "Решала со свитой — на станции и рядом с ней.",
                "Область ориентировочная. Босс бывает не в каждом рейде."
            ),
            Zone(
                206,
                -112,
                "Крепость",
                "Решала, Гуны (Найт, Биг Пайп и Бёрдай).",
                "Ночью с 22:00 до 07:00 возможен Жрец с сектантами."
            ),
        };

        static Color Ink(Spot spot)
        {
            if (spot.Feature == 15)
                return amber;
            if (spot.Feature == 16)
                return spawnInk;
            if (spot.Feature == 17)
                return mineInk;
            if (spot.Feature == 12)
                return C(0xff89bf);
            if (spot.Feature == 11)
                return C(0xff995d);
            if (spot.Feature == 8)
                return CardColor(spot.Name);
            if (spot.Feature == 9)
                return C(0xffce65);
            if (spot.Group == SpawnGroup)
                return spawnInk;
            if (spot.Group == BossGroup)
                return bossInk;
            return spot.Group == 0 ? fareInk[(int)spot.Info.Kind] : colors[spot.Group];
        }

        static Glyph Symbol(Spot spot)
        {
            if (spot.Feature == 12)
                return Glyph.Star;
            if (spot.Feature == 16)
                return Glyph.Note;
            if (spot.Feature == 8)
                return Glyph.Card;
            if (spot.Feature == 11)
                return Glyph.Skull;
            if (spot.Group == SpawnGroup)
                return Glyph.Start;
            return spot.Group == 0 ? (spot.Info.Icon ?? fareGlyph[(int)spot.Info.Kind]) : (Glyph)spot.Group;
        }

        void ExitFilters(Graphics g)
        {
            int[] stops = { 12, 82, 202, 292, 394, 494 };
            for (int i = 0; i < fares.Length; i++)
            {
                Fare kind = (Fare)i;
                bool available = !scav || (kind != Fare.Paid && kind != Fare.Item);
                var r = new Rectangle(stops[i], 62, stops[i + 1] - stops[i] - 6, 34);
                var color = available ? fareInk[i] : C(0x7d847f);
                if (available)
                    Button(
                        g,
                        r,
                        "",
                        "Тип выхода · " + fares[i],
                        delegate
                        {
                            fare = kind;
                            selected = null;
                            UpdateSpots();
                        },
                        color,
                        kind == fare
                    );
                else
                    Fill(g, r, 7, C(0x202522));
                DrawGlyph(g, fareGlyph[i], r.X + 15, 79, 16, color);
                Txt(g, fares[i], new Rectangle(r.X + 27, 62, r.Width - 27, 34), 12, color, true);
                if (fare == kind)
                    Fill(g, new Rectangle(r.X + 9, 94, r.Width - 18, 2), 1, color);
            }
        }

        int placedZones;

        void DrawZones(Graphics g)
        {
            placedZones = 0;
            if (mapId == 2)
                return;
            if (mapId == 3)
            {
                var note = new Rectangle(46, 114, 355, 25);
                Fill(g, note, 7, panel);
                Txt(g, "Коллонтай · возможен по всей карте (21+)", note, 12, bossInk, true, 1);
                occupied.Add(note);
            }
            foreach (
                var spot in (
                    plan != null ? extraZones.ToArray()
                    : woods ? forestZones
                    : new[] { zones[2], zones[0], zones[1] }
                )
            )
            {
                if (!visibleSpots.Contains(spot))
                    continue;
                var p = Pixel(spot.Position);
                float rx = zoom * (spot == zones[2] ? 25 : 19),
                    ry = zoom * 16;
                using (var tint = new SolidBrush(Color.FromArgb(48, bossInk)))
                    g.FillEllipse(tint, p.X - rx, p.Y - ry, rx * 2, ry * 2);
                using (var outline = new Pen(Color.FromArgb(224, bossInk), 1.4f))
                {
                    outline.DashPattern = new float[] { 4, 3 };
                    g.DrawEllipse(outline, p.X - rx, p.Y - ry, rx * 2, ry * 2);
                }
                string title =
                    woods || plan != null ? spot.Name
                    : spot == zones[2] ? "Решала · Гуны · Жрец"
                    : "Решала";
                int w = spot == zones[2] ? 146 : Math.Max(61, title.Length * 8 + 9);
                if (!viewport.Contains(Point.Round(p)))
                    continue;
                foreach (
                    var offset in new[]
                    {
                        spot == zones[2] ? new Point(-28, -39) : new Point(15, -9),
                        new Point(-w / 2, 13),
                        new Point(-w / 2, -33),
                        new Point(-w - 15, -9),
                        new Point(15, -9),
                        new Point(-w / 2, 32),
                        new Point(-w / 2, -52),
                        new Point(-w + 25, -39),
                        new Point(-w + 22, 25),
                        new Point(-21, 25),
                    }
                )
                {
                    var r = new Rectangle((int)p.X + offset.X, (int)p.Y + offset.Y, w, 19);
                    if (!CanPlace(r))
                        continue;
                    occupied.Add(r);
                    placedZones++;
                    using (var line = new Pen(bossInk, 1.25f))
                        g.DrawLine(
                            line,
                            p.X,
                            p.Y,
                            Math.Max(r.Left, Math.Min(r.Right, p.X)),
                            Math.Max(r.Top, Math.Min(r.Bottom, p.Y))
                        );
                    Fill(g, r, 5, Color.FromArgb(244, 49, 29, 23));
                    Txt(g, title, r, 11, bossInk, true, 1);
                    LabelHit(r, spot);
                    break;
                }
            }
        }

        void LabelHit(Rectangle r, Spot spot)
        {
            if (mode != Mode.Explore)
                return;
            buttons.Add(
                new ButtonArea
                {
                    Bounds = r,
                    Hint = spot.Name,
                    Click = delegate
                    {
                        selected = spot;
                    },
                }
            );
        }

        void Details(Graphics g)
        {
            var spot = selected;
            if (
                spot == null
                || spot.Info == null
                || mode != Mode.Explore
                || terrain == null
                || (layer != 0 && upper == null)
            )
                return;
            var p = Point.Round(Pixel(spot.Position));
            if (!viewport.Contains(p))
                return;
            var ink = Ink(spot);
            int y = p.Y < 247 ? 292 : 122;
            var card = new Rectangle(39, y, 396, 85);
            Fill(g, new Rectangle(card.X - 2, y + 2, 400, 87), 11, Color.FromArgb(115, 0, 0, 0));
            Fill(g, card, 10, C(0x151b19));
            Fill(g, new Rectangle(40, y + 14, 3, 57), 1, ink);
            DrawGlyph(g, Symbol(spot), 62, y + 18, 20, ink);
            string type = SpotType(spot);
            Txt(g, type + "  ·  " + spot.Name, new Rectangle(79, y + 4, 317, 27), 14, ink, true);
            Txt(g, spot.Info.First, new Rectangle(54, y + 31, 372, 22), 13, paper);
            Txt(g, spot.Info.Second, new Rectangle(54, y + 53, 372, 23), 12, C(0xc8cec5));
            // Card and dismiss action take priority over labels on the map beneath them.
            buttons.Insert(
                0,
                new ButtonArea
                {
                    Bounds = card,
                    Hint = "Закрыть подсказку",
                    Click = delegate
                    {
                        selected = null;
                    },
                }
            );
            using (var line = new Pen(muted, 1.6f))
            {
                g.DrawLine(line, 408, y + 13, 418, y + 23);
                g.DrawLine(line, 418, y + 13, 408, y + 23);
            }
        }

        // Shared 24-unit drawings keep filter icons and compact map symbols consistent.
        static void DrawGlyph(Graphics g, Glyph glyph, float x, float y, float size, Color ink)
        {
            var state = g.Save();
            g.TranslateTransform(x - size / 2, y - size / 2);
            g.ScaleTransform(size / 24f, size / 24f);
            using (var pen = new Pen(ink, size < 15 ? 2.7f : 2.1f))
            using (var brush = new SolidBrush(ink))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (glyph)
                {
                    case Glyph.Exit:
                        g.DrawLines(
                            pen,
                            new[] { new Point(11, 3), new Point(4, 3), new Point(4, 21), new Point(11, 21) }
                        );
                        g.DrawLine(pen, 10, 12, 21, 12);
                        g.DrawLines(pen, new[] { new Point(16, 7), new Point(21, 12), new Point(16, 17) });
                        break;
                    case Glyph.Crate:
                        g.DrawRectangle(pen, 3, 7, 18, 13);
                        g.DrawLine(pen, 7, 7, 8, 4);
                        g.DrawLine(pen, 8, 4, 16, 4);
                        g.DrawLine(pen, 16, 4, 17, 7);
                        g.DrawLine(pen, 3, 12, 21, 12);
                        g.DrawLine(pen, 12, 11, 12, 14);
                        break;
                    case Glyph.Aid:
                        g.FillRectangle(brush, 9, 3, 6, 18);
                        g.FillRectangle(brush, 3, 9, 18, 6);
                        break;
                    case Glyph.Star:
                        g.DrawPolygon(
                            pen,
                            new Point[]
                            {
                                new Point(12, 2),
                                new Point(15, 9),
                                new Point(23, 9),
                                new Point(17, 14),
                                new Point(19, 22),
                                new Point(12, 18),
                                new Point(5, 22),
                                new Point(7, 14),
                                new Point(1, 9),
                                new Point(9, 9),
                            }
                        );
                        break;
                    case Glyph.Card:
                        g.DrawRectangle(pen, 2, 5, 20, 14);
                        g.DrawLine(pen, 2, 10, 22, 10);
                        g.DrawLine(pen, 6, 15, 10, 15);
                        break;
                    case Glyph.Key:
                        g.DrawEllipse(pen, 3, 3, 10, 10);
                        g.DrawLine(pen, 12, 12, 21, 21);
                        g.DrawLine(pen, 16, 16, 19, 13);
                        g.DrawLine(pen, 20, 20, 22, 18);
                        break;
                    case Glyph.Pin:
                        g.DrawEllipse(pen, 5, 2, 14, 14);
                        g.FillEllipse(brush, 9, 6, 6, 6);
                        g.DrawLine(pen, 12, 16, 12, 22);
                        break;
                    case Glyph.Skull:
                        using (var shape = new GraphicsPath(FillMode.Alternate))
                        {
                            shape.AddBezier(3, 12, 0, -1, 24, -1, 21, 12);
                            shape.AddLines(
                                new[]
                                {
                                    new Point(21, 12),
                                    new Point(20, 15),
                                    new Point(17, 16),
                                    new Point(17, 21),
                                    new Point(7, 21),
                                    new Point(7, 16),
                                    new Point(4, 15),
                                }
                            );
                            shape.CloseFigure();
                            shape.AddEllipse(5, 8, 6, 6);
                            shape.AddEllipse(13, 8, 6, 6);
                            shape.AddRectangle(new Rectangle(11, 17, 2, 4));
                            g.FillPath(brush, shape);
                        }
                        break;
                    case Glyph.Coin:
                        g.DrawEllipse(pen, 2, 2, 20, 20);
                        g.DrawLine(pen, 10, 7, 10, 18);
                        g.DrawLine(pen, 10, 7, 14, 7);
                        g.DrawArc(pen, 11, 7, 6, 6, -90, 180);
                        g.DrawLine(pen, 8, 13, 14, 13);
                        if (size >= 15)
                            g.DrawLine(pen, 8, 16, 14, 16);
                        break;
                    case Glyph.Note:
                        g.DrawRectangle(pen, 5, 2, 14, 20);
                        g.DrawLine(pen, 9, 8, 15, 8);
                        g.DrawLine(pen, 9, 13, 14, 13);
                        break;
                    case Glyph.Start:
                        g.DrawEllipse(pen, 5, 5, 14, 14);
                        g.DrawLine(pen, 12, 1, 12, 6);
                        g.DrawLine(pen, 12, 18, 12, 23);
                        g.DrawLine(pen, 1, 12, 6, 12);
                        g.DrawLine(pen, 18, 12, 23, 12);
                        break;
                    case Glyph.Flare:
                        g.DrawLine(pen, 5, 21, 12, 11);
                        g.DrawLine(pen, 8, 22, 14, 13);
                        g.DrawLine(pen, 13, 7, 12, 3);
                        g.DrawLine(pen, 17, 8, 20, 4);
                        g.DrawLine(pen, 18, 12, 22, 13);
                        break;
                    case Glyph.Pair:
                        g.FillEllipse(brush, 3, 4, 8, 8);
                        g.FillEllipse(brush, 13, 4, 8, 8);
                        g.FillPie(brush, 1, 13, 11, 13, 180, 180);
                        g.FillPie(brush, 12, 13, 11, 13, 180, 180);
                        break;
                    case Glyph.Layers:
                        g.DrawPolygon(
                            pen,
                            new[] { new Point(2, 8), new Point(12, 3), new Point(22, 8), new Point(12, 13) }
                        );
                        g.DrawLines(pen, new[] { new Point(2, 14), new Point(12, 20), new Point(22, 14) });
                        break;
                }
            }
            g.Restore(state);
        }
    }
}
