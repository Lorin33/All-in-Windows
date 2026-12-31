using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Xml;

partial class Island
{
    sealed partial class RaidMap
    {
        // Static reference data from json.tarkov.dev/regular/maps and the-hideout/tarkov-dev src/data/maps.json.
        // Dataset rows are x,z,category with optional side, display name and cost.
        static readonly Dictionary<string, string> exitNames = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            { "Gate m", "Медпалатка" },
            { "Cellars", "Подвалы" },
            { "Gate 3", "Ворота 3" },
            { "Gate 2", "Ворота 2" },
            { "Gate 0", "Ворота 0" },
            { "Gate_o", "Ворота О" },
            { "Office Window", "Окно офиса" },
            { "Camera Bunker Door", "Дверь бункера" },
            { "factory_secret_ark", "Тайный выход · Ковчег" },
            { "EXFIL_Train", "Бронепоезд" },
            { "Coastal_South_Road", "Южная дорога" },
            { "Scav_Coastal_South", "Южная дорога" },
            { "Shorl_free", "Тропа на Берег" },
            { "Shorl_free_scav", "Тропа на Берег" },
            { "Shorl_free_vent", "Тропа на Берег" },
            { "Alpinist_light", "Горный перевал" },
            { "lighthouse_secret_minefield", "Минное поле" },
            { "Nothern_Checkpoint", "Северный КПП" },
            { "Scav_Underboat_Hideout", "Укрытие под лодкой" },
            { "Scav_Hideout_at_the_grotto", "Грот" },
            { "Scav_Industrial_zone", "Промзона" },
            { "tunnel_shared", "Тоннель" },
            { "RedRebel_alp", "Скальный спуск" },
            { "Adm Basement", "Подвал администрации" },
            { "Tunnel", "Тоннель" },
            { "Rock Passage", "Проход в скалах" },
            { "Lighthouse", "Маяк" },
            { "Smugglers_Trail_coop", "Тропа контрабандистов" },
            { "Svetliy Dead End", "Тупик Светлого" },
            { "Lighthouse_pass", "Тропа на Маяк" },
            { "Wrecked Road", "Разрушенная дорога" },
            { "Scav Road to Customs", "Дорога на Таможню" },
            { "Road to Customs", "Дорога на Таможню" },
            { "Pier Boat", "Катер на пирсе" },
            { "Shorl_V-Ex", "Авто" },
            { "Shorl_V-Ex_UN", "Авто ООН" },
            { "Alpinist", "Скальный спуск" },
            { "EXFIL_vent", "Вентшахта" },
            { "EXFIL_Bunker_D2", "Д-2" },
            { "EXFIL_Bunker", "Гермодверь" },
            { "EXFIL_ScavCooperation", "Земли Диких" },
            { "reserve_secret_minefield", "Минное поле" },
            { "lab_Hangar_Gate", "Ангар" },
            { "lab_Elevator_Med", "Медлифт" },
            { "lab_Elevator_Cargo", "Грузовой лифт" },
            { "lab_Elevator_Main", "Главный лифт" },
            { "lab_Vent", "Вентиляция" },
            { "lab_Parking_Gate", "Парковка" },
            { "lab_Under_Storage_Collector", "Коллектор" },
            { "Heli", "Вертолёт" },
            { "eol_water_exit", "Водный выход" },
            { "secret_note_povod", "Записка · Повод" },
            { "labir_exit", "Выход из лабиринта" },
            { "labyrinth_secret_tagilla_key", "Ключ Ариадны" },
            { "Sandbox_VExit", "Авто" },
            { "Sandbox_VExit_UN", "Авто ООН" },
            { "Sniper_exit", "Сигнальная ракета" },
            { "Nakatani_stairs_free_exit", "Лестница Накатани" },
            { "UN Roadblock", "Блокпост ООН" },
            { "East Gate", "Восточные ворота" },
            { "Exit_E10_coop", "Совместный выход" },
            { "Scav_coop_exit", "Совместный выход" },
            { "Hole Exfill", "Дыра в заборе" },
            { "ex_interchange_pmc_railway", "Железная дорога" },
            { "ex_interchange_scav_railway", "Железная дорога" },
            { "ex_interchange_pmc_emercom", "КПП МЧС" },
            { "ex_interchange_scav_emercom", "КПП МЧС" },
            { "ex_interchange_pmc_auto", "Авто" },
            { "ex_interchange_pmc_auto_UN", "Авто ООН" },
            { "ex_interchange_pmc_saferoom", "Безопасная комната" },
            { "ex_interchange_scav_powerstation", "Электростанция" },
            { "E7_car", "Авто" },
            { "E7_car_UN", "Авто ООН" },
        };

        sealed class RegionPlan
        {
            public readonly string Title,
                Key,
                Url,
                Data;
            public readonly int Rotation;
            public readonly double[] D;
            public readonly float Scale;
            public readonly PointF Mid;
            public bool Vector
            {
                get { return Url.EndsWith(".svg"); }
            }
            public bool Grid
            {
                get { return Url == "grid"; }
            }

            public RegionPlan(string title, string key, string url, int angle, double[] d, string data)
            {
                Title = title;
                Key = key;
                Url = url;
                Rotation = angle;
                D = d;
                Data = data;
                var a = Axes(d[0], d[1]);
                var b = Axes(d[2], d[3]);
                Scale = Math.Min(436 / Math.Abs(a.X - b.X), 278 / Math.Abs(a.Y - b.Y));
                Mid = new PointF((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            }

            PointF Axes(double x, double z)
            {
                if (Rotation == 90)
                    return new PointF((float)z, (float)x);
                if (Rotation == 270)
                    return new PointF((float)-z, (float)-x);
                return new PointF((float)x, (float)-z);
            }

            public PointF Screen(PointF p)
            {
                return new PointF(238 + (p.X - Mid.X) * Scale, 159 + (p.Y - Mid.Y) * Scale);
            }

            public PointF Corner(int x, int y)
            {
                double tile = Key == "the-lab" ? 175.0 / 8 : 32;
                return Screen(
                    new PointF((float)((D[5] - tile * x) / D[4]), (float)((D[7] - tile * y) / D[6]))
                );
            }

            public PointF ProjectAt(double x, double z)
            {
                return Screen(Axes(x, z));
            }

            public string FileName
            {
                get
                {
                    return Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "WinTool",
                        "Maps",
                        Path.GetFileName(Url)
                    );
                }
            }

            public void Load(List<Spot> list, List<Spot> areas, List<PointF> stops)
            {
                foreach (string row in Data.Split(';'))
                {
                    if (row.Length == 0)
                        continue;
                    var v = row.Split(',');
                    var p = ProjectAt(
                        double.Parse(v[0], CultureInfo.InvariantCulture),
                        double.Parse(v[1], CultureInfo.InvariantCulture)
                    );
                    int level = int.Parse(v[2]);
                    int k = int.Parse(v[3]);
                    if (k >= 8)
                    {
                        list.Add(Reference(p, level, k, v.Length > 4 ? v[4] : "Black Division"));
                        continue;
                    }
                    if (k == 7)
                    {
                        stops.Add(p);
                        continue;
                    }
                    if (k == 5)
                    {
                        areas.Add(
                            new Spot(
                                p.X,
                                p.Y,
                                k,
                                v[4],
                                Side.Both,
                                1,
                                level,
                                new Guide(
                                    Fare.All,
                                    "Возможная зона появления.",
                                    "Местоположение в рейде не отслеживается."
                                )
                            )
                        );
                        continue;
                    }
                    var side =
                        v.Length < 5 ? Side.Both
                        : v[4] == "pmc" ? Side.Pmc
                        : v[4] == "scav" ? Side.Scav
                        : Side.Both;
                    if (k == 0)
                    {
                        string raw = v[5],
                            n = raw.ToLowerInvariant();
                        int cost = int.Parse(v[6]);
                        var kind =
                            cost >= 100 || n.Contains("v-ex") || n.Contains("vexit") || n.Contains("_auto")
                                ? Fare.Paid
                            : n.Contains("совм.")
                            || n.Contains("coop")
                            || n.Contains("cooperation")
                            || n == "tunnel_shared"
                                ? Fare.Coop
                            : cost > 0
                            || n.Contains("secret")
                            || n.Contains("sniper")
                            || n.Contains("alpinist")
                            || n.Contains("saferoom")
                                ? Fare.Item
                            : Fare.Free;
                        string localized;
                        var caption = exitNames.TryGetValue(raw, out localized)
                            ? localized
                            : raw.Replace("ex_interchange_", "")
                                .Replace("ex_groundzero_", "")
                                .Replace("lab_", "")
                                .Replace("EXFIL_", "")
                                .Replace("_", " ");
                        list.Add(
                            new Spot(
                                p.X,
                                p.Y,
                                0,
                                caption,
                                side,
                                1,
                                level,
                                new Guide(
                                    kind,
                                    kind == Fare.Paid ? "Платный выход. Сверьте тариф в рейде."
                                        : kind == Fare.Coop ? "Совместная эвакуация с другой стороной."
                                        : kind == Fare.Item ? "Необходим предмет. Уточните условия в рейде."
                                        : "Проверьте доступность и условия в списке рейда.",
                                    "Справочная точка · " + Title
                                )
                            )
                        );
                    }
                    else
                        list.Add(
                            new Spot(
                                p.X,
                                p.Y,
                                k,
                                k == 6 ? "Возможный спавн"
                                    : k == 3 ? "Запертая дверь"
                                    : k == 2 ? "Медикаменты"
                                    : "Контейнер",
                                side,
                                1,
                                level
                            )
                        );
                }
            }
        }

        RegionPlan plan;
        int mapId;
        bool transit;
        readonly List<Spot> extra = new List<Spot>(),
            extraZones = new List<Spot>();
        readonly List<PointF> stops = new List<PointF>();
        readonly Dictionary<int, List<Spot>> pinSets = new Dictionary<int, List<Spot>>();
        readonly Dictionary<int, List<Waypoint>> routes = new Dictionary<int, List<Waypoint>>();
        string MapTitle
        {
            get
            {
                return plan != null ? plan.Title
                    : woods ? "Лес"
                    : "Таможня";
            }
        }
        bool HasStops
        {
            get { return woods || stops.Count > 0; }
        }

        void SwitchMap(int id)
        {
            choosing = false;
            if (mapId == id)
                return;
            RestoreRoute();
            generation++;
            fetching = debugMap = false;
            pinSets[mapId] = manual;
            routes[mapId] = route;
            if (!pinSets.TryGetValue(id, out manual))
                manual = new List<Spot>();
            if (!routes.TryGetValue(id, out route))
                route = new List<Waypoint>();
            mapId = id;
            step = 0;
            mines = DefaultMines;
            woods = id == 1;
            plan = id < 2 ? null : atlas[id - 2];
            extra.Clear();
            extraZones.Clear();
            stops.Clear();
            if (woods)
                foreach (var place in forestPlaces)
                {
                    if (place.Type == PlaceType.Stop)
                        stops.Add(place.Position);
                }
            if (plan != null)
                plan.Load(extra, extraZones, stops);
            ConfigureFeatures();
            transit = false;
            choosing = false;
            exitsOnly = false;
            selected = null;
            mode = Mode.Explore;
            fare = Fare.All;
            zoom = 1;
            offsetX = offsetY = 0;
            if (terrain != null)
                terrain.Dispose();
            LoadFields();
            terrain = ReadLayer(0);
            SetLayer(showBosses && MapKey == "interchange" ? 2 : 0);
            Text = "AIW · " + MapTitle;
            StartCache();
        }

        void Picker(Graphics g)
        {
            Fill(g, new Rectangle(10, 55, 480, 373), 11, panel);
            buttons.RemoveAll(b => b.Bounds.Top >= 55 && b.Bounds.Left < 490 && b.Bounds.Top < 430);
            for (int i = 0; i < atlas.Length + 2; i++)
            {
                int id = i;
                string name =
                    i == 0 ? "Таможня"
                    : i == 1 ? "Лес"
                    : atlas[i - 2].Title;
                if (i > 1 && atlas[i - 2].Grid)
                    name += " · схема";
                var r = new Rectangle(13 + (i % 2) * 239, 60 + (i / 2) * 40, 234, 35);
                Button(
                    g,
                    r,
                    name,
                    name,
                    delegate
                    {
                        SwitchMap(id);
                    },
                    id == mapId ? amber : paper,
                    id == mapId,
                    "Segoe UI",
                    13
                );
            }
        }

        void TransitLabels(Graphics g)
        {
            if (layer != 0 || !transit || exitsOnly || !HasStops)
                return;
            DrawStopNames(g);
        }

        Bitmap VectorImage(int floor)
        {
            var doc = new XmlDocument { XmlResolver = null };
            using (
                var reader = XmlReader.Create(
                    VectorFile(floor),
                    new XmlReaderSettings
                    {
                        DtdProcessing = DtdProcessing.Prohibit,
                        XmlResolver = null,
                        MaxCharactersInDocument = 18000000,
                    }
                )
            )
                doc.Load(reader);
            var root = doc.DocumentElement;
            var view = root.GetAttribute("viewBox").Split(' ');
            double width = double.Parse(view[2], CultureInfo.InvariantCulture),
                height = double.Parse(view[3], CultureInfo.InvariantCulture);
            var bmp = new Bitmap((int)(1800 * width / height), 1800);
            try
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(floor == 0 ? C(0x283832) : Color.Transparent);
                    g.ScaleTransform((float)(bmp.Width / width), (float)(1800 / height));
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    string groupId =
                        floor == 0 ? (plan.Vector ? "ground" : "Ground_Level") : LevelAt(floor).Source;
                    var rootGroup = doc.SelectSingleNode("//*[@id='" + groupId + "']");
                    if (rootGroup == null)
                        throw new InvalidDataException("Missing map level");
                    var groups = new List<XmlElement>();
                    foreach (XmlNode node in rootGroup.ChildNodes)
                        if (node is XmlElement)
                            groups.Add((XmlElement)node);
                    if (floor != 0)
                    {
                        var stairs = groups.FindAll(e => e.GetAttribute("class") == "stairs");
                        foreach (var e in stairs)
                        {
                            groups.Remove(e);
                            groups.Add(e);
                        }
                    }
                    foreach (XmlElement group in groups)
                    {
                        string c = group.GetAttribute("class");
                        if (c.Contains("danger"))
                            continue;
                        using (
                            var ink = new SolidBrush(
                                C(
                                    c == "stairs" ? 0xffc356
                                    : c == "floor" ? 0x9ca99e
                                    : c.Contains("building") ? 0x746e5f
                                    : c == "water" ? 0x254967
                                    : c == "building" ? 0x988a70
                                    : c == "rock" ? 0x777362
                                    : c == "tarmac" ? 0x626568
                                    : c == "land" ? 0x334a36
                                    : c == "cement" ? 0x545851
                                    : 0x564f42
                                )
                            )
                        )
                        {
                            foreach (var el in FloorPaths(doc, group))
                            {
                                if (plan.Vector)
                                {
                                    string cls = el.GetAttribute("class");
                                    if (
                                        el.GetAttribute("id") == "border_path"
                                        || cls.Contains("hazard")
                                        || c == "tm-quests"
                                        || c == "tm-boundary"
                                    )
                                        continue;
                                    ink.Color = ChartColor(cls.Length == 0 ? c : cls);
                                }
                                var path = System
                                    .Windows.Media.Geometry.Parse(el.GetAttribute("d"))
                                    .GetFlattenedPathGeometry();
                                using (var shape = new GraphicsPath())
                                {
                                    foreach (var f in path.Figures)
                                    {
                                        shape.StartFigure();
                                        var last = f.StartPoint;
                                        foreach (System.Windows.Media.PathSegment segment in f.Segments)
                                        {
                                            var poly = segment as System.Windows.Media.PolyLineSegment;
                                            if (segment is System.Windows.Media.LineSegment)
                                            {
                                                var end = ((System.Windows.Media.LineSegment)segment).Point;
                                                shape.AddLine(
                                                    (float)last.X,
                                                    (float)last.Y,
                                                    (float)end.X,
                                                    (float)end.Y
                                                );
                                                last = end;
                                                continue;
                                            }
                                            if (poly == null)
                                                continue;
                                            foreach (var pt in poly.Points)
                                            {
                                                shape.AddLine(
                                                    (float)last.X,
                                                    (float)last.Y,
                                                    (float)pt.X,
                                                    (float)pt.Y
                                                );
                                                last = pt;
                                            }
                                        }
                                        if (f.IsClosed)
                                            shape.CloseFigure();
                                    }
                                    ApplyTranslation(el, shape);
                                    if (shape.PointCount > 0)
                                    {
                                        if (c == "map_border" || c == "fence" || c == "railroad")
                                        {
                                            using (var outline = new Pen(C(0x899487), .75f))
                                                g.DrawPath(outline, shape);
                                        }
                                        else
                                            g.FillPath(ink, shape);
                                    }
                                }
                            }
                        }
                    }
                }
                bmp.RotateFlip(RotateFlipType.Rotate180FlipNone);
                return bmp;
            }
            catch
            {
                bmp.Dispose();
                throw;
            }
        }

        void DrawVector(Graphics g, TileSet image)
        {
            var a = Pixel(plan.ProjectAt(plan.D[2], plan.D[3]));
            var b = Pixel(plan.ProjectAt(plan.D[0], plan.D[1]));
            g.DrawImage(image.Images[Point.Empty], RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y));
        }
    }
}
