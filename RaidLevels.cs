using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;

partial class Island
{
    sealed partial class RaidMap
    {
        // Internal ids 0/1/2... retain the original Customs numbering (surface/basement/upper).
        sealed class Level
        {
            public readonly int Id,
                Order;
            public readonly string Label,
                Name,
                Source;

            public Level(int id, string label, string name, string source = "", int order = 99)
            {
                Id = id;
                Label = label;
                Name = name;
                Source = source;
                Order =
                    order == 99
                        ? (
                            id == 1 ? -1
                            : id == 0 ? 1
                            : id
                        )
                        : order;
            }
        }

        static readonly Level ground = new Level(0, "1", "Первый этаж"),
            surface = new Level(0, "Карта", "Общий план", "", 0);
        static readonly Level[] noFloors = { ground };
        static readonly Dictionary<string, Level[]> levels = new Dictionary<string, Level[]>
        {
            {
                "customs",
                new[]
                {
                    new Level(1, "−1", "Подземелья"),
                    ground,
                    new Level(2, "2", "Второй этаж"),
                    new Level(3, "3", "Третий этаж"),
                    new Level(4, "4", "Четвёртый этаж"),
                }
            },
            {
                "factory",
                new[]
                {
                    new Level(1, "−1", "Тоннели", "tunnels"),
                    ground,
                    new Level(2, "2", "Второй этаж", "2nd"),
                    new Level(3, "3", "Третий этаж", "3rd"),
                }
            },
            {
                "ground-zero",
                new[]
                {
                    new Level(1, "−1", "Гараж", "garage"),
                    ground,
                    new Level(2, "2", "Второй этаж", "2nd"),
                    new Level(3, "3", "Третий этаж", "3rd"),
                }
            },
            {
                "reserve",
                new[]
                {
                    new Level(1, "−1", "Бункеры", "bunkers"),
                    ground,
                    new Level(2, "2", "Второй этаж", "2nd"),
                    new Level(3, "3", "Третий этаж", "3rd"),
                    new Level(4, "4", "Четвёртый этаж", "4th"),
                    new Level(5, "5", "Пятый этаж", "5th"),
                }
            },
            {
                "the-lab",
                new[]
                {
                    new Level(1, "−1", "Технический этаж", "technical"),
                    ground,
                    new Level(2, "2", "Второй этаж", "2nd"),
                }
            },
            {
                "streets-of-tarkov",
                new[]
                {
                    new Level(1, "−1", "Подземелья", "underground"),
                    ground,
                    new Level(2, "2", "Второй этаж", "floor-2nd"),
                    new Level(3, "3", "Третий этаж", "floor-3rd"),
                    new Level(4, "4", "Четвёртый этаж", "floor-4th"),
                    new Level(5, "5", "Пятый этаж", "floor-5th"),
                }
            },
            {
                "lighthouse",
                new[]
                {
                    ground,
                    new Level(2, "2", "Второй этаж", "floor-2nd"),
                    new Level(3, "3", "Третий этаж", "floor-3rd"),
                    new Level(4, "4", "Четвёртый этаж", "floor-4th"),
                    new Level(5, "5", "Пятый этаж", "floor-5th"),
                    new Level(6, "К", "Крыши", "roof"),
                }
            },
            {
                "end-of-the-line",
                new[]
                {
                    new Level(0, "1", "Депо"),
                    new Level(2, "2", "Верх депо", "depot-upper-level"),
                    new Level(3, "3", "TerraGroup", "terragroup-floor"),
                    new Level(4, "4", "Жилой сектор", "residential-floor"),
                    new Level(5, "5", "Медблок", "medical-floor"),
                    new Level(6, "6", "Верхний уровень", "upper-floor"),
                }
            },
            {
                "shoreline",
                new[]
                {
                    new Level(1, "−1", "Подземелья", "Underground_Level"),
                    surface,
                    new Level(13, "1", "Первый этаж", "First_Floor", 1),
                    new Level(2, "2", "Второй этаж", "Second_Floor"),
                    new Level(3, "3", "Третий этаж", "Third_Floor"),
                }
            },
            {
                "interchange",
                new[]
                {
                    new Level(0, "P", "Парковка", "", 0),
                    new Level(2, "1", "Нижний торговый этаж", "First_Floor", 1),
                    new Level(3, "2", "Верхний торговый этаж", "Second_Floor", 2),
                }
            },
            { "terminal", new[] { surface, new Level(13, "1", "Первый этаж", "First_Floor", 1) } },
            {
                "icebreaker",
                new[]
                {
                    new Level(12, "−3", "Машинное отделение", "-3_engine_room", -3),
                    new Level(11, "−2", "Топливные насосы", "-2_fuel_pumps", -2),
                    new Level(1, "−1", "Склад и охрана", "-1_storage_security"),
                    new Level(0, "0", "Лазарет", "", 0),
                    new Level(2, "1", "Вертолётная площадка", "1_helipad"),
                    new Level(3, "2", "Спортзал и столовая", "2_gym_canteen"),
                    new Level(4, "3", "Архивы", "3_archives"),
                    new Level(5, "4", "Конференц-зал", "4_conference_room"),
                    new Level(6, "5", "Каюты", "5_cabins"),
                    new Level(7, "6", "Палуба офицеров", "6_officers_deck"),
                    new Level(8, "7", "Лестница перекрыта", "7_stairs_blocked"),
                    new Level(9, "8", "Мостик", "8_bridge"),
                    new Level(10, "9", "Крыша мостика", "9_bridge_roof"),
                }
            },
        };
        string MapKey
        {
            get { return plan == null ? (woods ? "woods" : "customs") : plan.Key; }
        }
        Level[] Available
        {
            get
            {
                Level[] items;
                return levels.TryGetValue(MapKey, out items) ? items : noFloors;
            }
        }

        Level LevelAt(int id)
        {
            foreach (var f in Available)
                if (f.Id == id)
                    return f;
            throw new ArgumentOutOfRangeException("id");
        }

        string SvgName(int id)
        {
            if (plan == null)
                return null;
            if (plan.Vector)
                return Path.GetFileName(plan.Url);
            if (id == 0)
                return null;
            switch (plan.Key)
            {
                case "interchange":
                    return "Interchange.svg";
                case "shoreline":
                    return "Shoreline.svg";
                case "terminal":
                    return "Terminal.svg";
                default:
                    return null;
            }
        }

        string VectorFile(int id)
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinTool",
                "Maps",
                SvgName(id)
            );
        }

        string LevelUrl(int id)
        {
            if (plan.Vector)
                return plan.Url;
            if (SvgName(id) != null)
                return "https://assets.tarkov.dev/maps/svg/" + SvgName(id);
            if (id == 0)
                return plan.Url;
            return plan.Url.Substring(0, plan.Url.LastIndexOf('/') + 1) + LevelAt(id).Source;
        }

#if WINTOOL_TEST
        void CheckPlans()
        {
            if (fields.Count > 0)
            {
                var sample = fields[0];
                Check(CrossesMines(sample[0], sample[2]), "Landmine polygon " + MapTitle);
                var keep = (bool[])shown.Clone();
                mines = false;
                var oldStarts = showStarts;
                var oldTransit = transit;
                showStarts = transit = false;
                for (int k = 0; k < shown.Length; k++)
                    shown[k] = k == 0;
                UpdateSpots();
                Refresh();
                ClickTest(this, 553, 442);
                Pump(40);
                Check(mines, "Mine toggle " + MapTitle);
                Snap(this, "mine-" + mapId);
                mines = false;
                Array.Copy(keep, shown, shown.Length);
                showStarts = oldStarts;
                transit = oldTransit;
                UpdateSpots();
                if (mapId == 1)
                {
                    var a = sample[0];
                    var b = sample[2];
                    route.Add(new Waypoint(new PointF(2 * a.X - b.X, 2 * a.Y - b.Y), 0));
                    route.Add(new Waypoint(new PointF(2 * b.X - a.X, 2 * b.Y - a.Y), 0));
                    Refresh();
                    Check(routeDanger, "Crossing warning even with mine layer off");
                    route.Clear();
                    Refresh();
                    Check(!routeDanger, "Warning clears after route removal");
                }
            }
            if (Available.Length < 2)
                return;
            foreach (var floor in Available)
            {
                if (floor.Id == 0)
                    continue;
                SetLayer(floor.Id);
                Refresh();
                bool present = upper != null && upper.Images.Count > 0;
                Check(
                    layer == floor.Id
                        && visibleSpots.TrueForAll(s => s.Floor == (floor.Id == 13 ? 0 : floor.Id)),
                    "Floor " + MapTitle + " " + floor.Name + (present ? " loaded" : " needs download")
                );
                if (
                    present
                    && (
                        mapId < 14
                        && (
                            floor.Id == 2 || floor.Id == 1 || floor.Id == 13 || floor.Id == 9 || floor.Id == 5
                        )
                    )
                )
                    Snap(this, "level-" + mapId + "-" + floor.Id);
            }
            SetLayer(0);
            Refresh();
        }

        void CheckRouteLevels()
        {
            SetLayer(0);
            ScaleAt(center, 1);
            bool savedStarts = showStarts;
            showStarts = false;
            showBosses = false;
            mode = Mode.Route;
            UseMap(new Point(178, 252));
            UseMap(new Point(234, 197));
            SetLayer(2);
            UseMap(new Point(237, 201));
            UseMap(new Point(321, 250));
            Refresh();
            Check(route.Count == 4 && route[2].Floor == 2 && route[1].Floor == 0, "Route retains floors");
            SetMode(Mode.Explore);
            Follow(1);
            Refresh();
            Check(layer == 0 && step == 1, "Route approach");
            Snap(this, "route-stairs");
            ClickTest(this, 452, 489);
            Pump(60);
            Check(step == 2 && layer == 2, "Follow route upstairs");
            Snap(this, "route-landing");
            ClickTest(this, 50, 489);
            Pump(50);
            Check(step == 1 && layer == 0, "Back downstairs");
            SetMode(Mode.Route);
            Undo();
            Undo();
            Check(route.Count == 2 && route[1].Floor == 0, "Undo across floors");
            route.Clear();
            showStarts = savedStarts;
            UpdateSpots();
            step = 0;
            mode = Mode.Explore;
            Refresh();
        }
#endif

        void LevelBar(Graphics g)
        {
            var items = Available;
            int width = Math.Min(53, 476 / items.Length),
                left = 12;
            foreach (var f in items)
            {
                int id = f.Id;
                bool active = id == layer;
                Button(
                    g,
                    new Rectangle(left, 62, width - 3, 34),
                    f.Label,
                    f.Name,
                    delegate
                    {
                        if (layer != id)
                        {
                            selected = null;
                            SetLayer(id);
                        }
                    },
                    active ? amber : paper,
                    active,
                    "Segoe UI",
                    13
                );
                left += width;
            }
            if (488 - left > 80)
                Txt(g, LevelAt(layer).Name, new Rectangle(left, 62, 488 - left, 34), 12, muted, true, 2);
        }

        readonly List<PointF[]> fields = new List<PointF[]>();
        bool mines;

        void LoadFields()
        {
            fields.Clear();
            string data;
            if (!mineData.TryGetValue(MapKey, out data))
                return;
            foreach (var row in data.Split(';'))
            {
                var values = row.Split(',');
                var poly = new PointF[values.Length / 2];
                for (int j = 0; j < poly.Length; j++)
                {
                    float x = float.Parse(values[2 * j], CultureInfo.InvariantCulture),
                        z = float.Parse(values[2 * j + 1], CultureInfo.InvariantCulture);
                    poly[j] =
                        plan != null ? plan.ProjectAt(x, z)
                        : woods ? Forest(x, z)
                        : Project(x, z);
                }
                fields.Add(poly);
            }
        }

        static readonly Color mineInk = C(0xff7967);

        void MineButton(Graphics g)
        {
            if (fields.Count == 0)
                return;
            Button(
                g,
                new Rectangle(505, 426, 110, 33),
                "Минные поля",
                "Показать известные границы минных полей",
                delegate
                {
                    mines = !mines;
                    if (mines)
                    {
                        exitsOnly = false;
                        SetLayer(0);
                    }
                },
                mines && layer == 0 ? mineInk : muted,
                mines && layer == 0,
                "Segoe UI",
                12
            );
        }

        void DrawFields(Graphics g)
        {
            if (layer != 0 || !mines || fields.Count == 0)
                return;
            using (
                var ink = new HatchBrush(
                    HatchStyle.ForwardDiagonal,
                    Color.FromArgb(180, mineInk),
                    Color.FromArgb(83, 188, 46, 34)
                )
            )
            using (var border = new Pen(mineInk, 1.25f))
            {
                foreach (var field in fields)
                {
                    var p = Array.ConvertAll(field, Pixel);
                    g.FillPolygon(ink, p);
                    g.DrawPolygon(border, p);
                    if (DefaultMines && zoom < 3)
                        using (var halo = new SolidBrush(Color.FromArgb(95, mineInk)))
                            g.FillEllipse(halo, p[0].X - 3, p[0].Y - 3, 6, 6);
                }
            }
        }

        static float Cross(PointF a, PointF b, PointF p)
        {
            return (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
        }

        static bool Touch(PointF a, PointF b, PointF c, PointF d)
        {
            return Math.Max(a.X, b.X) >= Math.Min(c.X, d.X)
                && Math.Max(c.X, d.X) >= Math.Min(a.X, b.X)
                && Math.Max(a.Y, b.Y) >= Math.Min(c.Y, d.Y)
                && Math.Max(c.Y, d.Y) >= Math.Min(a.Y, b.Y)
                && Cross(a, b, c) * Cross(a, b, d) <= 0
                && Cross(c, d, a) * Cross(c, d, b) <= 0;
        }

        bool CrossesMines(PointF a, PointF b)
        {
            foreach (var f in fields)
            {
                bool inside = false;
                for (int i = 0; i < f.Length; i++)
                {
                    var p = f[i];
                    var q = f[(i + 1) % f.Length];
                    if (Touch(a, b, p, q))
                        return true;
                    if ((p.Y > a.Y) != (q.Y > a.Y) && a.X < (q.X - p.X) * (a.Y - p.Y) / (q.Y - p.Y) + p.X)
                        inside = !inside;
                }
                if (inside)
                    return true;
            }
            return false;
        }

        static IEnumerable<System.Xml.XmlElement> FloorPaths(
            System.Xml.XmlDocument doc,
            System.Xml.XmlElement group
        )
        {
            foreach (
                System.Xml.XmlElement el in group.SelectNodes("descendant-or-self::*[local-name()='path']")
            )
                yield return el;
            foreach (System.Xml.XmlElement use in group.SelectNodes(".//*[local-name()='use']"))
            {
                var id = use.GetAttribute("href", "http://www.w3.org/1999/xlink");
                // The SVG clipping path references the ground again. Painting it here would obscure roads.
                if (id == "#the_ground")
                    continue;
                if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^#[a-zA-Z0-9_-]+$"))
                    continue;
                var target = doc.SelectSingleNode("//*[@id='" + id.Substring(1) + "']");
                if (target == null)
                    continue;
                foreach (
                    System.Xml.XmlElement path in target.SelectNodes(
                        "descendant-or-self::*[local-name()='path']"
                    )
                )
                {
                    var copy = (System.Xml.XmlElement)path.CloneNode(false);
                    copy.SetAttribute(
                        "transform",
                        use.GetAttribute("transform")
                            + " "
                            + ((System.Xml.XmlElement)target).GetAttribute("transform")
                    );
                    yield return copy;
                }
            }
        }

        static void ApplyTranslation(System.Xml.XmlElement el, GraphicsPath p)
        {
            float x = 0,
                y = 0;
            for (var n = el; n != null; n = n.ParentNode as System.Xml.XmlElement)
            {
                foreach (
                    System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                        n.GetAttribute("transform"),
                        @"translate\(([-.0-9]+)(?:[, ]+([-.0-9]+))?\)"
                    )
                )
                {
                    x += float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (m.Groups[2].Success)
                        y += float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                }
            }
            if (x != 0 || y != 0)
                using (var shift = new Matrix(1, 0, 0, 1, x, y))
                    p.Transform(shift);
        }

        sealed class Waypoint
        {
            public readonly PointF Position;
            public readonly int Floor;

            public Waypoint(PointF p, int floor)
            {
                Position = p;
                Floor = floor;
            }
        }

        int step;
        bool routeDanger;

        void Follow(int i)
        {
            if (i < 0 || i >= route.Count)
                return;
            if (StoryActive && i > 0 && zoom < 3)
                zoom = 4;
            step = i;
            var stop = route[i];
            selected = null;
            exitsOnly = false;
            if (layer != stop.Floor)
                SetLayer(stop.Floor);
            else
                UpdateSpots();
            offsetX = MapWidth * .5f - stop.Position.X * zoom;
            offsetY = MapHeight * .5f - stop.Position.Y * zoom;
            ClampView();
            Invalidate();
        }

        string Direction(int from, int to)
        {
            return (LevelAt(to).Order > LevelAt(from).Order ? "↑ " : "↓ ") + LevelAt(to).Label;
        }

        void DrawPath(Graphics g)
        {
            routeDanger = false;
            if (StoryActive)
            {
                if (layer == 0 && !exitsOnly)
                    DrawPier(g);
                return;
            }
            if (route.Count == 0)
                return;
            if (mode == Mode.Route)
            {
                var last = route[route.Count - 1];
                var at = Pixel(last.Position);
                if (last.Floor != layer)
                {
                    using (var ring = new Pen(spawnInk, 2))
                    {
                        ring.DashStyle = DashStyle.Dash;
                        g.DrawEllipse(ring, at.X - 11, at.Y - 11, 22, 22);
                    }
                    var hintBox = new Rectangle((int)at.X - 55, (int)at.Y + 15, 110, 21);
                    Fill(g, hintBox, 4, panel);
                    Txt(g, "Вход · " + LevelAt(last.Floor).Label, hintBox, 12, spawnInk, true, 1);
                }
                else if (viewport.Contains(hover))
                {
                    using (
                        var preview = new Pen(
                            layer == 0 && CrossesMines(last.Position, World(hover)) ? mineInk : amber,
                            1.5f
                        )
                    )
                    {
                        preview.DashStyle = DashStyle.Dot;
                        g.DrawLine(preview, at, hover);
                    }
                }
            }
            for (int i = 1; i < route.Count; i++)
            {
                var a = route[i - 1];
                var b = route[i];
                if (a.Floor != b.Floor)
                    continue;
                bool danger = a.Floor == 0 && CrossesMines(a.Position, b.Position);
                routeDanger |= danger;
                if (a.Floor != layer)
                    continue;
                var p = Pixel(a.Position);
                var q = Pixel(b.Position);
                var color = danger ? mineInk : amber;
                using (var outline = new Pen(panel, 5))
                    g.DrawLine(outline, p, q);
                using (var line = new Pen(color, 2.4f))
                {
                    line.DashStyle = DashStyle.Dash;
                    g.DrawLine(line, p, q);
                }
                float dx = q.X - p.X,
                    dy = q.Y - p.Y,
                    len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 23)
                    continue;
                dx /= len;
                dy /= len;
                var mid = new PointF((q.X + p.X) / 2, (q.Y + p.Y) / 2);
                if (!viewport.Contains(Point.Round(mid)) && viewport.Contains(Point.Round(p)))
                    mid = new PointF(p.X + dx * 24, p.Y + dy * 24);
                using (var brush = new SolidBrush(color))
                    g.FillPolygon(
                        brush,
                        new[]
                        {
                            new PointF(mid.X + 6 * dx, mid.Y + 6 * dy),
                            new PointF(mid.X - 5 * dx + 5 * dy, mid.Y - 5 * dy - 5 * dx),
                            new PointF(mid.X - 5 * dx - 5 * dy, mid.Y - 5 * dy + 5 * dx),
                        }
                    );
            }
            for (int i = 0; i < route.Count; i++)
            {
                if (route[i].Floor != layer)
                    continue;
                var p = Point.Round(Pixel(route[i].Position));
                if (!viewport.Contains(p))
                    continue;
                bool up = i + 1 < route.Count && route[i + 1].Floor != layer,
                    arrival = i > 0 && route[i - 1].Floor != layer;
                var dot = new Rectangle(p.X - 8, p.Y - 8, 17, 17);
                StoryPoint(dot, i);
                Fill(g, dot, 8, i == step ? amber : panel);
                Txt(g, (i + 1).ToString(), dot, 10, i == step ? panel : amber, true, 1);
                if (!up && !arrival)
                    continue;
                int target = up ? i + 1 : i - 1;
                string text = up
                    ? Direction(layer, route[target].Floor)
                    : "с " + LevelAt(route[target].Floor).Label;
                var r = new Rectangle(
                    p.X > 370 ? p.X - 74 : p.X + 11,
                    p.Y < 135 ? p.Y + 10 : p.Y - 27,
                    63,
                    24
                );
                Fill(g, r, 6, panel);
                Button(
                    g,
                    r,
                    text,
                    up ? "Показать выход с лестницы" : "Вернуться к входу на лестницу",
                    delegate
                    {
                        Follow(target);
                    },
                    up ? amber : spawnInk,
                    true,
                    "Segoe UI",
                    13
                );
            }
        }

        bool RouteStatus(Graphics g)
        {
            if (
                route.Count < 2
                || (StoryActive && exitsOnly)
                || mode != Mode.Explore
                || passThrough
                || selected != null
                || choosing
            )
                return false;
            step = Math.Max(0, Math.Min(route.Count - 1, step));
            var here = route[step];
            string title = "Шаг " + (step + 1) + "/" + route.Count;
            if (Available.Length > 1)
                title += "  ·  " + (MapKey == "icebreaker" ? "Палуба " : "Этаж ") + LevelAt(here.Floor).Label;
            if (step == route.Count - 1)
                title += "  ·  Финиш";
            else if (here.Floor != route[step + 1].Floor)
                title += "  ·  Переход " + Direction(here.Floor, route[step + 1].Floor);
            else
            {
                var next = route[step + 1].Position;
                var dx = next.X - here.Position.X;
                var dy = next.Y - here.Position.Y;
                float factor =
                    plan != null ? plan.Scale
                    : woods ? MetresToMap
                    : PixelsPerMetre;
                int metres = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) / factor);
                title += "  ·  " + metres + " м до №" + (step + 2);
            }
            if (StoryActive && step < story.Count)
                title = (step > 0 && step < 7 ? step + "/6  ·  " : "") + story[step].Name;
            if (routeDanger)
                title += "  ·  Мины!";
            Button(
                g,
                new Rectangle(12, 476, 76, 28),
                step == 0 ? "Старт" : "Назад",
                "К предыдущей точке",
                delegate
                {
                    Follow(Math.Max(0, step - 1));
                },
                paper,
                false,
                "Segoe UI",
                12
            );
            Txt(g, title, new Rectangle(89, 475, 318, 30), 12, routeDanger ? mineInk : amber, true, 1);
            Button(
                g,
                new Rectangle(409, 476, 79, 28),
                step == route.Count - 1 ? "С начала" : "Далее",
                "Показать следующий шаг",
                delegate
                {
                    Follow((step + 1) % route.Count);
                },
                amber,
                true,
                "Segoe UI",
                12
            );
            return true;
        }

        string RouteHint()
        {
            if (routeDanger)
                return "Маршрут пересекает минное поле. Измените путь.";
            if (Available.Length == 1)
                return "Нажимайте на карте, чтобы провести маршрут. Esc — готово.";
            if (route.Count > 0 && route[route.Count - 1].Floor != layer)
                return "Пунктир — вход с прошлого этажа. Отметьте выход.";
            return "Для перехода отметьте лестницу и выберите этаж вверху.";
        }
    }
}
